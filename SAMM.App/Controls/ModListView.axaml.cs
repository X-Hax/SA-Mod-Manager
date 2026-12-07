using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using SAMM.App.Controls.Dialogs;
using SAMM.Configuration.Mods;
using System.Collections.ObjectModel;
using SAMM.App.Views;

namespace SAMM.App.Controls
{
	public partial class ModListView : UserControl
	{
		public static readonly DirectProperty<ModListView, ObservableCollection<ModEntry>> ModEntriesProperty =
			AvaloniaProperty.RegisterDirect<ModListView, ObservableCollection<ModEntry>>(
				nameof(ModEntries),
				o => o.ModEntries,
				(o, v) => o.ModEntries = v
				);

		private ObservableCollection<ModEntry> modEntries = new ObservableCollection<ModEntry>();

		public ObservableCollection<ModEntry> ModEntries
		{
			get => modEntries;
			set => SetAndRaise(ModEntriesProperty, ref modEntries, value);
		}

		public ModListView()
		{
			InitializeComponent();
		}

		private void OpenModConfigDialog(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
		{
			if (sender is Button { DataContext: ModEntry item})
			{
				MainWindow window = TopLevel.GetTopLevel(this) as MainWindow;

				if (window != null)
				{
					ModConfigDialog dialog = new ModConfigDialog(item);
					window.ShowDialog(dialog);
				}
			}
			
		}
	}
}