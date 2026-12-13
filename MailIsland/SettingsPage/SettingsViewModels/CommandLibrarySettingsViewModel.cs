using System.Collections.ObjectModel;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared.Models.Automation;
using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Logic.Contacts;
using MailIsland.Models.Commands;
using MailIsland.Services.Commands;

namespace MailIsland.SettingsPage.SettingsViewModels;

/// <summary>指令库设置页。</summary>
public partial class CommandLibrarySettingsViewModel : ObservableObject
{
    private readonly MailIslandConfigHandler _config;
    private readonly CommandLibraryStore _commandStore;
    private readonly IActionService _actionService;
    private readonly ActionSet _emptyActions = new();

    [ObservableProperty]
    private CommandRule? _selectedCommand;

    [ObservableProperty]
    private bool _isDetailOpen;

    [ObservableProperty]
    private bool _isLibraryEnabled;

    [ObservableProperty]
    private string _groupSearchText = "";

    [ObservableProperty]
    private string _status = "修改后自动保存。";

    public CommandLibrarySettingsViewModel(
        MailIslandConfigHandler config,
        CommandLibraryStore commandStore,
        IActionService actionService)
    {
        _config = config;
        _commandStore = commandStore;
        _actionService = actionService;

        _commandStore.Load();
        _isLibraryEnabled = _commandStore.Data.Enabled;
        ReloadGroups();
    }

    public ObservableCollection<CommandRule> Commands => _commandStore.Commands;

    /// <summary>行动编辑区绑定的行动组；未选中指令时使用空行动组，避免控件收到空值。</summary>
    public ActionSet SelectedActions => SelectedCommand?.Actions ?? _emptyActions;

    public bool ContactGroupsEnabled => _config.Data.SettingsPages.ContactGroupsPage;

    public ObservableCollection<ContactGroupOptionViewModel> GroupOptions { get; } = new();

    public ObservableCollection<ContactGroupOptionViewModel> VisibleGroupOptions { get; } = new();

    public int SelectedGroupCount => GroupOptions.Count(option => option.IsSelected);

    public int SelectedRecipientCount
    {
        get
        {
            var ids = GroupOptions.Where(option => option.IsSelected).Select(option => option.Id);
            return ContactGroupResolver.Resolve(ids, _config.Data.ContactGroups).Members.Count;
        }
    }

    public string SummaryText =>
        $"已选 {SelectedGroupCount} 个通讯组，共 {SelectedRecipientCount} 位收件人。";

    partial void OnSelectedCommandChanged(CommandRule? value)
    {
        IsDetailOpen = value is not null;
        OnPropertyChanged(nameof(SelectedActions));
        foreach (var option in GroupOptions)
        {
            option.RefreshSelection();
        }

        RaiseSummaryChanged();
        _commandStore.SaveDebounced();
    }

    partial void OnIsLibraryEnabledChanged(bool value)
    {
        _commandStore.Data.Enabled = value;
        _commandStore.SaveDebounced();
        Status = value ? "指令库已启用。" : "指令库已停用。";

        if (!value)
        {
            _ = InterruptAllAsync();
        }
    }

    partial void OnGroupSearchTextChanged(string value) => RefreshVisibleGroups();

    /// <summary>重新读取通讯组；从通讯组页回来时也能看到最新的组。</summary>
    public void ReloadGroups()
    {
        OnPropertyChanged(nameof(ContactGroupsEnabled));
        GroupOptions.Clear();
        foreach (var group in _config.Data.ContactGroups)
        {
            GroupOptions.Add(new ContactGroupOptionViewModel(
                group,
                () => SelectedCommand,
                OnGroupSelectionChanged));
        }

        foreach (var option in GroupOptions)
        {
            option.RefreshSelection();
        }

        RefreshVisibleGroups();
        RaiseSummaryChanged();
    }

    public void AddCommand()
    {
        _commandStore.Load();

        var command = new CommandRule
        {
            Name = MakeUniqueName("新指令"),
            Enabled = false
        };

        var index = SelectedCommand is null
            ? _commandStore.Commands.Count
            : _commandStore.Commands.IndexOf(SelectedCommand) + 1;
        _commandStore.Commands.Insert(index, command);
        SelectedCommand = command;
        IsDetailOpen = true;
        _commandStore.SaveDebounced();
        Status = "已新建指令。配置完成后，在左侧列表中启用。";
    }

    /// <summary>删除指令并返回它原来的位置，供“撤回”恢复。</summary>
    public int DeleteCommand(CommandRule command)
    {
        var index = _commandStore.Commands.IndexOf(command);
        if (index < 0)
        {
            return -1;
        }

        _ = InterruptAsync(command);

        _commandStore.Commands.Remove(command);
        SelectedCommand = _commandStore.Commands.ElementAtOrDefault(index)
                          ?? _commandStore.Commands.LastOrDefault();
        IsDetailOpen = SelectedCommand is not null;
        _commandStore.SaveNow();
        Status = "已删除。";
        return index;
    }

    /// <summary>把刚删除的指令放回原位置。</summary>
    public void RestoreCommand(CommandRule command, int index)
    {
        _commandStore.Load();
        if (_commandStore.Commands.Contains(command))
        {
            SelectedCommand = command;
            return;
        }

        _commandStore.Commands.Insert(Math.Clamp(index, 0, _commandStore.Commands.Count), command);
        SelectedCommand = command;
        IsDetailOpen = true;
        _commandStore.SaveNow();
        Status = $"已恢复指令“{GetCommandName(command)}”。";
    }

    public void NormalizeSelectedName()
    {
        if (SelectedCommand is null)
        {
            return;
        }

        var baseName = SelectedCommand.Name.Trim();
        if (baseName.Length == 0)
        {
            baseName = "未命名指令";
        }

        var name = baseName;
        var index = 2;
        while (_commandStore.Commands.Any(command =>
                   !ReferenceEquals(command, SelectedCommand) &&
                   string.Equals(command.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{baseName} {index++}";
        }

        SelectedCommand.Name = name;
        _commandStore.SaveDebounced();
    }

    public void SetAllGroupsSelected(bool selected)
    {
        foreach (var option in GroupOptions)
        {
            option.IsSelected = selected;
        }

        _commandStore.SaveDebounced();
        RaiseSummaryChanged();
    }

    /// <summary>稍后保存；用于行动设置等没有变更事件的编辑。</summary>
    public void SaveSoon() => _commandStore.SaveDebounced();

    public void Flush() => _commandStore.SaveNow();

    private void RefreshVisibleGroups()
    {
        VisibleGroupOptions.Clear();
        var keyword = GroupSearchText.Trim();
        foreach (var option in GroupOptions)
        {
            if (keyword.Length == 0 ||
                option.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                VisibleGroupOptions.Add(option);
            }
        }
    }

    private void OnGroupSelectionChanged()
    {
        _commandStore.SaveDebounced();
        RaiseSummaryChanged();
    }

    private void RaiseSummaryChanged()
    {
        OnPropertyChanged(nameof(SelectedGroupCount));
        OnPropertyChanged(nameof(SelectedRecipientCount));
        OnPropertyChanged(nameof(SummaryText));
    }

    private async Task InterruptAllAsync()
    {
        foreach (var command in _commandStore.Commands.ToList())
        {
            await InterruptAsync(command);
        }
    }

    private async Task InterruptAsync(CommandRule command)
    {
        try
        {
            await _actionService.InterruptActionSetAsync(command.Actions);
        }
        catch
        {
            // 中断失败不影响删除或关闭开关。
        }
    }

    private static string GetCommandName(CommandRule command) =>
        string.IsNullOrWhiteSpace(command.Name) ? "未命名指令" : command.Name.Trim();

    private string MakeUniqueName(string baseName)
    {
        var name = baseName;
        var index = 2;
        while (_commandStore.Commands.Any(command =>
                   string.Equals(command.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{baseName} {index++}";
        }

        return name;
    }
}

/// <summary>指令详情里的一个通讯组选项。</summary>
public sealed class ContactGroupOptionViewModel : ObservableObject
{
    private readonly Func<CommandRule?> _getCommand;
    private readonly Action _changed;
    private bool _isSelected;

    public ContactGroupOptionViewModel(
        ContactGroup group,
        Func<CommandRule?> getCommand,
        Action changed)
    {
        Id = group.Id;
        Name = group.Name;
        MemberCount = group.Members.Count;
        _getCommand = getCommand;
        _changed = changed;
    }

    public string Id { get; }

    public string Name { get; }

    public int MemberCount { get; }

    public string DisplayText => $"{Name}（{MemberCount} 位收件人）";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!SetProperty(ref _isSelected, value))
            {
                return;
            }

            var command = _getCommand();
            if (command is not null)
            {
                if (value)
                {
                    if (!command.GroupIds.Contains(Id))
                    {
                        command.GroupIds.Add(Id);
                    }
                }
                else
                {
                    command.GroupIds.Remove(Id);
                }
            }

            _changed();
        }
    }

    public void RefreshSelection()
    {
        SetProperty(
            ref _isSelected,
            _getCommand()?.GroupIds.Contains(Id) == true,
            nameof(IsSelected));
    }
}
