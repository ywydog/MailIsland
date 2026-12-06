using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.ConfigHandlers;
using MailIsland.Logic.Config;
using MailIsland.Logic.Mail;
using MailIsland.Services.Commands;

namespace MailIsland.SettingsPage.SettingsViewModels;

/// <summary>通讯组设置页。</summary>
public partial class ContactGroupSettingsViewModel : ObservableObject
{
    private readonly MailIslandConfigHandler _config;
    private readonly CommandLibraryStore _commandStore;
    private CancellationTokenSource? _saveCts;

    [ObservableProperty]
    private ContactGroupViewModel? _selectedGroup;

    [ObservableProperty]
    private bool _isDetailOpen;

    [ObservableProperty]
    private string _status = "修改后自动保存。";

    public ContactGroupSettingsViewModel(
        MailIslandConfigHandler config,
        CommandLibraryStore commandStore)
    {
        _config = config;
        _commandStore = commandStore;

        foreach (var group in config.Data.ContactGroups)
        {
            Groups.Add(new ContactGroupViewModel(group, SaveDebounced));
        }
    }

    public ObservableCollection<ContactGroupViewModel> Groups { get; } = new();

    partial void OnSelectedGroupChanged(ContactGroupViewModel? value) =>
        IsDetailOpen = value is not null;

    public void AddGroup()
    {
        var name = MakeUniqueName("新通讯组");
        var model = new ContactGroup { Name = name };
        Groups.Add(new ContactGroupViewModel(model, SaveDebounced));
        SelectedGroup = Groups[^1];
        SaveNow();
    }

    public void DeleteGroup(ContactGroupViewModel group)
    {
        var index = Groups.IndexOf(group);
        Groups.Remove(group);
        _config.Data.NotifyContactGroupIds.Remove(group.Id);
        SelectedGroup = Groups.ElementAtOrDefault(index) ?? Groups.LastOrDefault();
        IsDetailOpen = SelectedGroup is not null;
        SaveNow();
    }

    public List<string> GetGroupReferences(string groupId)
    {
        _commandStore.Load();
        var references = _commandStore.Commands
            .Where(command => command.GroupIds.Contains(groupId))
            .Select(command => $"指令库：{(!string.IsNullOrWhiteSpace(command.Name) ? command.Name : "未命名指令")}")
            .ToList();

        if (_config.Data.NotifyGroupFilterEnabled &&
            _config.Data.NotifyContactGroupIds.Contains(groupId))
        {
            references.Add("消息提醒：通讯组提醒");
        }

        return references;
    }

    public void AddMember()
    {
        SelectedGroup?.AddMember();
        SaveDebounced();
    }

    public void RemoveMember(ContactMemberViewModel member)
    {
        SelectedGroup?.RemoveMember(member);
        SaveDebounced();
    }

    public void NormalizeSelectedGroupName()
    {
        if (SelectedGroup is null)
        {
            return;
        }

        var baseName = SelectedGroup.Name.Trim();
        if (baseName.Length == 0)
        {
            baseName = "未命名通讯组";
        }

        var name = baseName;
        var index = 2;
        while (Groups.Any(group =>
                   !ReferenceEquals(group, SelectedGroup) &&
                   string.Equals(group.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{baseName} {index++}";
        }

        SelectedGroup.Name = name;
        SaveDebounced();
    }

    public void Save()
    {
        _config.Data.ContactGroups = Groups.Select(group => group.ToModel()).ToList();
        Status = _config.Save() ? "已保存。" : "保存失败，请检查磁盘空间。";
    }

    public void SaveNow()
    {
        _saveCts?.Cancel();
        Save();
    }

    public void SaveDebounced()
    {
        _saveCts?.Cancel();
        var cts = new CancellationTokenSource();
        _saveCts = cts;

        _ = SaveLaterAsync(cts);
    }

    private async Task SaveLaterAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(400, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                Save();
            }
        }
        catch (OperationCanceledException)
        {
            // 后面的修改会重新安排保存。
        }
    }

    private string MakeUniqueName(string baseName)
    {
        var name = baseName;
        var index = 2;
        while (Groups.Any(group =>
                   string.Equals(group.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{baseName} {index++}";
        }

        return name;
    }
}

/// <summary>通讯组列表里的一项。</summary>
public partial class ContactGroupViewModel : ObservableObject
{
    private readonly Action _changed;

    public ContactGroupViewModel(ContactGroup model, Action changed)
    {
        Id = model.Id;
        _name = model.Name;
        _changed = changed;
        Members = new ObservableCollection<ContactMemberViewModel>(
            model.Members.Select(member => new ContactMemberViewModel(member, changed)));
        Members.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(MemberCount));
            _changed();
        };
    }

    public string Id { get; }

    [ObservableProperty]
    private string _name = "";

    public ObservableCollection<ContactMemberViewModel> Members { get; }

    public int MemberCount => Members.Count;

    partial void OnNameChanged(string value) => _changed();

    public void AddMember() =>
        Members.Add(new ContactMemberViewModel(new ContactGroupMember(), _changed));

    public void RemoveMember(ContactMemberViewModel member) => Members.Remove(member);

    public ContactGroup ToModel() => new()
    {
        Id = Id,
        Name = Name.Trim(),
        Members = Members.Select(member => member.ToModel()).ToList()
    };
}

/// <summary>通讯组里的一个收件人。</summary>
public partial class ContactMemberViewModel : ObservableObject
{
    private readonly Action _changed;

    public ContactMemberViewModel(ContactGroupMember model, Action changed)
    {
        Id = model.Id;
        _name = model.Name;
        _email = model.Email;
        _changed = changed;
    }

    public string Id { get; }

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _email = "";

    public bool HasEmailError =>
        !string.IsNullOrWhiteSpace(Email) && !EmailAddressValidator.IsValid(Email);

    public string EmailError => HasEmailError ? "邮箱格式不正确。" : "";

    partial void OnNameChanged(string value) => _changed();

    partial void OnEmailChanged(string value)
    {
        OnPropertyChanged(nameof(HasEmailError));
        OnPropertyChanged(nameof(EmailError));
        _changed();
    }

    public ContactGroupMember ToModel() => new()
    {
        Id = Id,
        Name = Name.Trim(),
        Email = Email.Trim()
    };
}
