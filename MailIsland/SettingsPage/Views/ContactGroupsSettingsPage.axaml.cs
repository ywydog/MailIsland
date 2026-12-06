using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Controls;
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
[SettingsPageInfo(GlobalConstants.ContactGroupsSettingsPageId, "通讯组",
    FluentIcons.ContactCardGroupRegular, FluentIcons.ContactCardGroupRegular)]
public partial class ContactGroupsSettingsPage : SettingsPageBase
{
    public ContactGroupsSettingsPage()
    {
        InitializeComponent();

        ViewModel = new ContactGroupSettingsViewModel(
            IAppHost.GetService<MailIslandConfigHandler>(),
            IAppHost.GetService<CommandLibraryStore>());
        DataContext = ViewModel;

        AddGroupButton.Click += (_, _) => ViewModel.AddGroup();
        AddMemberButton.Click += (_, _) => ViewModel.AddMember();
        DeleteGroupButton.Click += OnDeleteGroupClick;
        GroupNameBox.LostFocus += (_, _) => ViewModel.NormalizeSelectedGroupName();
        GroupList.PointerReleased += (_, _) =>
        {
            if (ViewModel.SelectedGroup is not null)
            {
                ViewModel.IsDetailOpen = true;
            }
        };
    }

    public ContactGroupSettingsViewModel ViewModel { get; }

    private async void OnDeleteGroupClick(object? sender, RoutedEventArgs e)
    {
        var group = ViewModel.SelectedGroup;
        if (group is null)
        {
            return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var referencedBy = ViewModel.GetGroupReferences(group.Id);
        if (referencedBy.Count > 0)
        {
            await new FAContentDialog
            {
                Title = "无法删除",
                Content = $"该通讯组正被以下项目引用：\n\n{string.Join("\n", referencedBy)}\n\n请先在指令库或消息提醒页取消引用后再删除。",
                CloseButtonText = "知道了",
                DefaultButton = FAContentDialogButton.Close
            }.ShowAsync(topLevel);
            return;
        }

        var result = await new FAContentDialog
        {
            Title = "删除通讯组",
            Content = $"确定删除“{group.Name}”吗？此操作不可撤销。",
            PrimaryButtonText = "删除",
            CloseButtonText = "取消",
            DefaultButton = FAContentDialogButton.Close
        }.ShowAsync(topLevel);

        if (result == FAContentDialogResult.Primary)
        {
            ViewModel.DeleteGroup(group);
        }
    }

    private void OnRemoveMemberClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ContactMemberViewModel member })
        {
            ViewModel.RemoveMember(member);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ViewModel.SaveNow();
    }
}
