using Avalonia.Controls;
using DialogHostAvalonia;
using SAMM.App.Controls;
using SAMM.App.Controls.Dialogs;
using SAMM.App.Models;
using SAMM.Configuration.Mods;
using SAMM.Utilities;
using System;
using System.Threading.Tasks;

namespace SAMM.App.Views;

public partial class MainWindow : Window
{
	private ModEntry selectedMod 
	{
		get
		{
			//if (ModList != null)
			//	return (ModEntry)ModList.SelectedItem;
			//else
				return null;
		}
	}

	public void ShowDialog(Control? control)
	{
		try
		{
			PART_DialogHost.Child = control;
			DialogHost.Show(PART_DialogHost, "MainWindowDialogHost");
		}
		catch (Exception ex)
		{
			ExceptionHandler.Throw(ex);
		}
	}

	public bool ShowMessage(string header, string message)
	{
		MessagePopupDialog popup = new MessagePopupDialog(header, message);
		PART_DialogHost.Child = popup;
		MainWindowDialogHost.IsOpen = true;

		return popup.IsOK;
	}

	public void ShowException(Exception ex)
	{
		PART_DialogHost.Child = new ExceptionHandlerDialog(ex);
		MainWindowDialogHost.IsOpen = true;
	}

	public MainWindow()
	{
		InitializeComponent();

		DataContext = new MainWindowViewModel();
	}

    public MainWindow(string[]? args)
    {
        InitializeComponent();

		ExceptionHandler.Initialize(ShowException);
		MessageHandler.Initialize(ShowMessage);

        DataContext = new MainWindowViewModel();

		if (args != null)
			RunArgs(args);
    }

	private void RunArgs(string[] args)
	{
		for (int i = 0; i < args.Length; i++)
		{
			string arg = args[i];
			switch (arg)
			{
				case "-l":
					Logger.InitLogger();
					break;
			}
		}
	}

	private MainWindowViewModel ViewModel { get { return (MainWindowViewModel)DataContext; } }

	private void CodeList_Unsort(object? sender, Avalonia.Input.PointerPressedEventArgs e)
	{
		CodeList.CollectionView.SortDescriptions.Clear();
	}

	private void GameSelectionChanged(object? sender, Avalonia.Controls.SelectionChangedEventArgs e)
	{
		ViewModel.Load();
		foreach (var column in CodeList.Columns)
		{
			if (column.Header != null)
				column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
		}
	}

	private void Window_Closing(object? sender, Avalonia.Controls.WindowClosingEventArgs e)
	{
		ViewModel.SaveManagerSettings();
	}

	private void OpenProfileDialog(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
	{
		if (ViewModel.UserProfiles != null)
			ShowDialog(new ProfileManagerDialog(ViewModel.UserProfiles, ViewModel.GameConfig.ProfilesPath));
	}

	#region Button Presses
	private void SaveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
	{
		ViewModel.SaveManagerSettings();
		ViewModel.SaveGameSettings();

		ViewModel.LoadModEntries();
	}

	private void SaveAndPlay(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
	{
		SaveClick(sender, e);

		string customExecutable = ModEntry.GetCustomExecutable(ViewModel.ModEntries);

		ViewModel.GameConfig.LaunchGame(customExecutable);
	}

	#endregion
}