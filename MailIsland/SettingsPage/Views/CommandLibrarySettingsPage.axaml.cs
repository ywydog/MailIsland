using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Helpers.UI;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.UI;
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

        AddCommandButton.Click += OnAddCommandClick;
        DeleteCommandButton.Click += OnDeleteCommandClick;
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
        LostFocus += (_, _) => ViewModel.SaveSoon();
    }

    public CommandLibrarySettingsViewModel ViewModel { get; }

    private void OnAddCommandClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.AddCommand();
        this.ShowToast(new ToastMessage("已新建指令，请在右侧配置。")
        {
            Severity = FAInfoBarSeverity.Success
        });
    }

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

        var name = string.IsNullOrWhiteSpace(command.Name) ? "未命名指令" : command.Name;
        var result = await new FAContentDialog
        {
            Title = "删除指令",
            Content = $"确定要删除指令“{name}”吗？删除后可在 10 秒内撤回。",
            PrimaryButtonText = "删除",
            CloseButtonText = "取消",
            DefaultButton = FAContentDialogButton.Close
        }.ShowAsync(topLevel);

        if (result != FAContentDialogResult.Primary)
        {
            return;
        }

        var index = ViewModel.DeleteCommand(command);
        if (index < 0)
        {
            return;
        }

        var restoreButton = new Button
        {
            Content = "撤回"
        };
        var toast = new ToastMessage($"已删除指令“{name}”。")
        {
            Severity = FAInfoBarSeverity.Success,
            ActionContent = restoreButton,
            Duration = TimeSpan.FromSeconds(10)
        };
        restoreButton.Click += (_, _) =>
        {
            ViewModel.RestoreCommand(command, index);
            toast.Close();
        };
        this.ShowToast(toast);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ViewModel.Flush();
    }
}
