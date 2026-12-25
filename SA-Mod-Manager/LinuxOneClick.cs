using SAModManager.UI;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SAModManager
{
    internal static partial class LinuxOneClick
    {
        private const string desktopId = "sa-mod-manager";
        private const string desktopFile = desktopId + ".desktop";

        public static bool Matches(Game game, string uri) =>
            uri.StartsWith(game.oneClickName + ":", StringComparison.OrdinalIgnoreCase)
            && !uri.AsSpan().ContainsAny('\r', '\n'); // One URI per pipe line.

        private static bool IsConfigured(Game game) =>
            App.GamesList.Contains(game) && Util.IsStringValid(GamesInstall.GetGameExePath(game, game.gameDirectory));

        public static bool ShouldSelectOnStartup(Game game, IEnumerable<string> uris, bool alreadyRunning) =>
            !alreadyRunning && IsConfigured(game) && uris.Any(uri => OneClickInstall.TryParseLinuxUri(uri, out _, out _));

        public static bool SelectGame(string uri)
        {
            var game = GamesInstall.GetSupportedGames().FirstOrDefault(game => Matches(game, uri));
            if (game != null && IsConfigured(game))
            {
                if (game != App.CurrentGame)
                    (App.Current.MainWindow as MainWindow)?.ComboGameSelection_SetNewItem(game);

                if (game == App.CurrentGame)
                    return true;
            }

            new MessageWindow(Lang.GetString("MessageWindow.Errors.GamePathFailed.Title"), Lang.GetString("MessageWindow.Errors.GamePathFailed"),
                MessageWindow.WindowType.IconMessage, MessageWindow.Icons.Warning).ShowDialog();

            return false;
        }

        /// <summary>
        /// Builds the desktop entry's Exec command to open one-click install links
        /// in the manager's current Proton prefix.
        /// </summary>
        private static string LaunchCommand(string flatpakId)
        {
            var args = new List<string>();
            string executable = Environment.ProcessPath;
            Util.AdjustPathForWindows(ref executable);
            if (Environment.GetEnvironmentVariable("STEAM_COMPAT_DATA_PATH") is string data)
            {
                string[] tools = Environment.GetEnvironmentVariable("STEAM_COMPAT_TOOL_PATHS")?.Split(':', StringSplitOptions.RemoveEmptyEntries) ?? [];
                string proton = tools.FirstOrDefault(dir => Util.LinuxFileExists(dir + "/proton"));
                if (proton == null)
                {
                    // Without steam's tool list, WINELOADER is under Proton's files/ directory.
                    string loader = Environment.GetEnvironmentVariable("WINELOADER");
                    Util.AdjustPathForWindows(ref loader);
                    int files = loader.LastIndexOf("/files/", StringComparison.Ordinal);
                    if (files < 0 || !Util.LinuxFileExists(loader[..files] + "/proton"))
                        throw new IOException("Start SA Mod Manager through Steam to locate Proton.");

                    proton = loader[..files];
                }

                Util.AdjustPathForWindows(ref data);
                args.Add("STEAM_COMPAT_DATA_PATH=" + data);
                foreach (string key in new[] { "STEAM_COMPAT_CLIENT_INSTALL_PATH", "STEAM_COMPAT_TOOL_PATHS",
                    "STEAM_COMPAT_INSTALL_PATH", "STEAM_COMPAT_LIBRARY_PATHS",
                    "SteamAppId", "SteamGameId", "PROTON_USE_WOW64", "PROTON_NO_ESYNC", "PROTON_NO_FSYNC" })
                {
                    if (Environment.GetEnvironmentVariable(key) is string value)
                        args.Add(key + "=" + value);
                }

                // Run in the same steam Linux runtime when the tool list includes one.
                string runtime = tools.FirstOrDefault(dir => Util.LinuxFileExists(dir + "/_v2-entry-point") && Util.LinuxFileExists(dir + "/run"));
                if (runtime != null)
                {
                    // A browser launch doesn't inherit steam's working directory mount.
                    string directory = executable[..executable.LastIndexOf('/')];
                    var mounts = (Environment.GetEnvironmentVariable("STEAM_COMPAT_MOUNTS") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries);
                    args.Add("STEAM_COMPAT_MOUNTS=" + string.Join(':', mounts.Append(directory).Distinct()));
                    args.AddRange([runtime + "/run", "--"]);
                }

                // runinprefix reuses the prefix without waiting for the running manager to exit.
                args.AddRange([proton + "/proton", "runinprefix"]);
            }
            else
            {
                string prefix = Environment.GetEnvironmentVariable("WINEPREFIX") ?? Environment.GetEnvironmentVariable("WINECONFIGDIR");
                Util.AdjustPathForWindows(ref prefix);
                args.Add("WINEPREFIX=" + prefix);
                if (Environment.GetEnvironmentVariable("WINEARCH") is string arch)
                    args.Add("WINEARCH=" + arch);

                string loader = Environment.GetEnvironmentVariable("WINELOADER");
                Util.AdjustPathForWindows(ref loader);
                args.Add(loader);
            }

            static string EscapeExecArgument(string argument) =>
                "\"" + argument.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "\\$").Replace("`", "\\`")
                    .Replace("\\", "\\\\").Replace("%", "%%").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";

            args.Add(executable);
            string launcher = flatpakId == null ? "env" : "flatpak run --command=env " + EscapeExecArgument(flatpakId);
            return launcher + " " + string.Join(" ", args.Select(EscapeExecArgument)) + " %u";
        }

        private static string XdgDirectory(string path)
        {
            Util.AdjustPathForLinux(ref path);
            var directory = new DirectoryInfo(path);
            if (!directory.Exists)
            {
                var owner = new SecurityIdentifier(WellKnownSidType.WinCreatorOwnerRightsSid, null);
                var security = new DirectorySecurity();
                security.SetOwner(owner);
                security.AddAccessRule(new FileSystemAccessRule(owner, FileSystemRights.FullControl, AccessControlType.Allow));
                directory.Create(security);
            }

            return directory.FullName;
        }

        private static string EnsureXdgFileExists(string directory, string name)
        {
            string path = Util.XdgFilePath(directory, name);
            if (!File.Exists(path))
                File.Open(path, FileMode.CreateNew).Dispose();

            return path;
        }

        [GeneratedRegex(@"(?m)^Exec=[^\r\n]*")]
        private static partial Regex DesktopExecRegex();

        /// <summary>
        /// Checks if a .desktop file for the SA Mod Manager already exists on startup.
        /// If it does, then determines whether or not the Exec line must be updated
        /// based on current environment since proton version can change/update etc.
        /// </summary>
        public static void UpdateDesktopFile()
        {
            try
            {
                string flatpakId = Environment.GetEnvironmentVariable("FLATPAK_ID");
                bool sandboxed = flatpakId != null || Flatpak.IsWineSandboxed();
                if (sandboxed && flatpakId == null)
                    return;

                string applications = Util.XdgHome("XDG_DATA_HOME", "/.local/share", sandboxed) + "/applications";
                Util.AdjustPathForLinux(ref applications);
                if (!File.Exists(Path.Combine(applications, desktopFile)))
                    return;

                string file = Util.XdgFilePath(applications, desktopFile);
                string previous = File.ReadAllText(file);
                string updated = DesktopExecRegex().Replace(previous, _ => "Exec=" + LaunchCommand(flatpakId), 1);
                if (updated != previous)
                    File.WriteAllText(file, updated);
            }
            catch (Exception ex)
            {
                Logger.Log("Linux one-click launch command update failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Creates or updates the Linux desktop file for one-click install links.
        /// Detects the current proton or wine prefix used and then registers the linux
        /// mimetypes for supported games.
        /// </summary>
        public static async Task Register(MainWindow window)
        {
            string flatpakId = Environment.GetEnvironmentVariable("FLATPAK_ID");
            bool sandboxed = flatpakId != null || Flatpak.IsWineSandboxed();

            try
            {
                string data = Util.XdgHome("XDG_DATA_HOME", "/.local/share", sandboxed);
                string config = Util.XdgHome("XDG_CONFIG_HOME", "/.config", sandboxed);

                // Skip registration if steam's private home would hide the handler from the desktop.
                if (!sandboxed && (Environment.GetEnvironmentVariable("PRESSURE_VESSEL_SHARE_HOME") == "0"
                    || data.Contains("/.var/app/com.steampowered.App")))
                {
                    window.UpdateManagerStatusText(Lang.GetString("UpdateStatus.OneClickPrivateHome"), 10000);
                    return;
                }

                bool canInstallIcon = true;
                if (sandboxed && (flatpakId == null || !Flatpak.HasWritableDesktopMounts(data, config, out canInstallIcon)))
                {
                    window.UpdateManagerStatusText(Lang.GetString("UpdateStatus.OneClickFlatpak"), 10000);
                    return;
                }

                string applications = XdgDirectory(data + "/applications");
                string configDirectory = XdgDirectory(config);
                string unixConfig = configDirectory;
                string unixApplications = applications;
                Util.AdjustPathForWindows(ref unixConfig);
                Util.AdjustPathForWindows(ref unixApplications);
                if (unixConfig == unixApplications)
                    throw new IOException("Cannot safely replace the XDG associations file.");

                EnsureXdgFileExists(configDirectory, "mimeapps.list");
                string file = EnsureXdgFileExists(applications, desktopFile);
                string previous = File.ReadAllText(file);
                string type = "x-scheme-handler/" + App.CurrentGame.oneClickName;

                // Keep previously registered games in the shared desktop entry.
                string registered = previous.Split('\n').FirstOrDefault(line => line.StartsWith("MimeType=", StringComparison.Ordinal)) ?? "";
                var types = GamesInstall.GetSupportedGames().Where(game => Util.IsStringValid(game.oneClickName))
                    .Select(game => "x-scheme-handler/" + game.oneClickName)
                    .Where(mime => mime == type || registered.Contains(mime + ";", StringComparison.Ordinal)).Distinct();
                string desktop = "[Desktop Entry]\nType=Application\nName=SA Mod Manager\nNoDisplay=true\nTerminal=false\n"
                    + $"Icon={desktopId}\nExec={LaunchCommand(flatpakId)}\nMimeType={string.Join(';', types)};\n";

                if (previous != desktop)
                    File.WriteAllText(file, desktop);

                await RegisterMimeAssociation(data, config, type);

                // Flatpak can share applications without sharing the host icon theme.
                if (!canInstallIcon)
                    return;

                string icons = XdgDirectory(data + "/icons/hicolor/256x256/apps");
                string icon = EnsureXdgFileExists(icons, desktopId + ".png");
                using var image = App.GetResourceStream(new Uri("Icons/SADXModManager_.png", UriKind.Relative)).Stream;
                if (new FileInfo(icon).Length != image.Length)
                {
                    using var output = File.Create(icon);
                    image.CopyTo(output);
                }
            }
            catch (Exception ex)
            {
                Logger.Log("Linux one-click registration failed: " + ex.Message);
                window.UpdateManagerStatusText(Lang.GetString("UpdateStatus.OneClickFailed"), 10000);
            }
        }

        private static async Task RegisterMimeAssociation(string data, string config, string type)
        {
            const string hostTool = "/run/host/usr/bin/xdg-mime";
            string tool = Util.LinuxFileExists(hostTool) ? hostTool : "/usr/bin/xdg-mime";
            if (!Util.LinuxFileExists(tool))
                throw new IOException("Cannot find xdg-mime. Flatpak Steam needs host-os:ro access.");

            var info = new ProcessStartInfo(@"\\?\unix\usr\bin\env")
            {
                UseShellExecute = false,
                ArgumentList = { "XDG_DATA_HOME=" + data, "XDG_CONFIG_HOME=" + config, tool, "default", desktopFile, type }
            };

            using var process = Process.Start(info);
            if (process == null)
                return;

            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new IOException($"xdg-mime exited with code {process.ExitCode}.");
        }
    }
}
