using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Icons;
using ClassIsland.Shared;
using FluentAvalonia.UI.Controls;
using MailIsland.ConfigHandlers;
using MailIsland.Services.Commands;
using MailIsland.SettingsPage.SettingsViewModels;
using MailIsland.Shared;

namespace MailIsland.SettingsPage.Views;

[FullWidthPage]
[Group(GlobalConstants.SettingsGroupId)]
[SettingsPageInfo(GlobalConstants.CommandLibrarySettingsPageId, "指令库",
    FluentIcons.LibraryRegular, FluentIcons.LibraryRegular)]
public partial class CommandLibrarySettingsPage : SettingsPageBase
{
    public CommandLibrarySettingsPage()
    {
        InitializeComponent();

        ViewModel = new CommandLibrarySettingsViewModel(
            IAppHost.GetService<MailIslandConfigHandler>(),
            IAppHost.GetService<CommandLibraryStore>(),
            IAppHost.GetService<IActionService>());
        DataContext = ViewModel;

        AddCommandButton.Click += (_, _) => ViewModel.AddCommand();
        DeleteCommandButton.Click += OnDeleteCommandClick;
        EditActionsButton.Click += OnEditActionsClick;
        SelectAllGroupsButton.Click += (_, _) => ViewModel.SetAllGroupsSelected(true);
        ClearGroupsButton.Click += (_, _) => ViewModel.SetAllGroupsSelected(false);
        CommandNameBox.LostFocus += (_, _) => ViewModel.NormalizeSelectedName();
        CommandList.PointerReleased += (_, _) =>
        {
            if (ViewModel.SelectedCommand is not null)
            {
                ViewModel.IsDetailOpen = true;
            }
        };
        Loaded += (_, _) => ViewModel.ReloadGroups();
    }

    public CommandLibrarySettingsViewModel ViewModel { get; }

    private async void OnDeleteCommandClick(object? sender, RoutedEventArgs e)
    {
        var command = ViewModel.SelectedCommand;
        if (command is null)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var result = await new FAContentDialog
        {
            Title = "删除指令",
            Content = $"确定要删除“{command.Name}”吗？删除后不能恢复。",
            PrimaryButtonText = "删除",
            CloseButtonText = "取消",
            DefaultButton = FAContentDialogButton.Close
        }.ShowAsync(topLevel);

        if (result == FAContentDialogResult.Primary)
        {
            ViewModel.DeleteCommand(command);
        }
    }

    private async void OnEditActionsClick(object? sender, RoutedEventArgs e)
    {
        await ViewModel.EditActionsAsync(TopLevel.GetTopLevel(this));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ViewModel.Flush();
    }
}
