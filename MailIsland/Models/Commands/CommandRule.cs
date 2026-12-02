using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text.Json.Serialization;
using ClassIsland.Shared.Models.Automation;
using CommunityToolkit.Mvvm.ComponentModel;
using MailIsland.Logic.Commands;

namespace MailIsland.Models.Commands;

/// <summary>一条指令：邮件标题符合要求时，按顺序执行下面的行动。</summary>
public partial class CommandRule : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>给用户看的名字，不参与匹配。</summary>
    [ObservableProperty]
    private string _name = "新指令";

    /// <summary>邮件标题要匹配的文字。</summary>
    [ObservableProperty]
    private string _subject = "";

    /// <summary>标题匹配方式。</summary>
    [ObservableProperty]
    private CommandMatchMode _matchMode = CommandMatchMode.Exact;

    /// <summary>是否启用这条指令。</summary>
    [ObservableProperty]
    private bool _enabled;

    /// <summary>这条指令可以使用的通讯组 Id。</summary>
    public ObservableCollection<string> GroupIds { get; set; } = new();

    /// <summary>标题匹配后要执行的行动。</summary>
    [ObservableProperty]
    private ActionSet _actions = new();

    public CommandRule()
    {
        SubscribeActions(_actions);
    }

    /// <summary>给下拉框用的匹配方式序号（0 完全一样，1 包含即可）。</summary>
    [JsonIgnore]
    public int MatchModeIndex
    {
        get => (int)MatchMode;
        set
        {
            var index = value == 1 ? 1 : 0;
            if ((int)MatchMode == index)
            {
                return;
            }

            MatchMode = (CommandMatchMode)index;
            OnPropertyChanged(nameof(MatchModeIndex));
        }
    }

    partial void OnMatchModeChanged(CommandMatchMode value) =>
        OnPropertyChanged(nameof(MatchModeIndex));

    partial void OnActionsChanged(ActionSet? oldValue, ActionSet newValue)
    {
        if (oldValue is not null)
        {
            oldValue.ActionItems.CollectionChanged -= OnActionItemsChanged;
        }

        if (newValue is not null)
        {
            SubscribeActions(newValue);
        }

        OnPropertyChanged(nameof(Actions));
    }

    private void SubscribeActions(ActionSet actionSet)
    {
        actionSet.ActionItems.CollectionChanged += OnActionItemsChanged;
    }

    private void OnActionItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        OnPropertyChanged(nameof(Actions));
}
