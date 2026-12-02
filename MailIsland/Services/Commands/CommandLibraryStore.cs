using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using ClassIsland.Shared.Helpers;
using MailIsland.Models.Commands;
using MailIsland.Shared;
using Microsoft.Extensions.Logging;

namespace MailIsland.Services.Commands;

/// <summary>commands.json 的根对象。</summary>
public sealed class CommandLibraryData
{
    /// <summary>指令库总开关。</summary>
    public bool Enabled { get; set; } = true;

    public ObservableCollection<CommandRule> Commands { get; set; } = new();
}

/// <summary>指令库存储：读写插件配置目录下的 commands.json。</summary>
public sealed class CommandLibraryStore
{
    private readonly ILogger<CommandLibraryStore> _logger;
    private readonly object _loadLock = new();
    private readonly HashSet<CommandRule> _tracked = new();

    private CancellationTokenSource? _saveDebounce;
    private string? _path;
    private bool _loaded;

    public CommandLibraryStore(ILogger<CommandLibraryStore> logger)
    {
        _logger = logger;
    }

    public CommandLibraryData Data { get; private set; } = new();

    public ObservableCollection<CommandRule> Commands => Data.Commands;

    /// <summary>从磁盘加载。重复调用安全。</summary>
    public void Load()
    {
        lock (_loadLock)
        {
            if (_loaded)
            {
                return;
            }

            Directory.CreateDirectory(GlobalConstants.PluginConfigFolder);
            _path = Path.Combine(GlobalConstants.PluginConfigFolder, "commands.json");

            try
            {
                Data = ConfigureFileHelper.LoadConfig<CommandLibraryData>(_path) ?? new CommandLibraryData();
                Data.Commands ??= new ObservableCollection<CommandRule>();

                foreach (var command in Data.Commands)
                {
                    command.Id = string.IsNullOrWhiteSpace(command.Id)
                        ? Guid.NewGuid().ToString("N")
                        : command.Id;
                    command.Name ??= "新指令";
                    command.Subject ??= "";
                    command.GroupIds ??= new ObservableCollection<string>();
                    command.Actions ??= new ClassIsland.Shared.Models.Automation.ActionSet();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "读取指令库失败，本次使用空列表：{Path}", _path);
                Data = new CommandLibraryData();
            }

            Data.Commands.CollectionChanged += OnCommandsChanged;
            foreach (var command in Data.Commands)
            {
                Track(command);
            }

            _loaded = true;
        }
    }

    /// <summary>立即保存。</summary>
    public void SaveNow()
    {
        lock (_loadLock)
        {
            if (!_loaded || string.IsNullOrEmpty(_path))
            {
                return;
            }

            try
            {
                ConfigureFileHelper.SaveConfig(_path, Data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "保存指令库失败：{Path}", _path);
            }
        }
    }

    /// <summary>稍等片刻再保存，避免每输入一个字就写一次磁盘。</summary>
    public async void SaveDebounced(int delayMs = 400)
    {
        _saveDebounce?.Cancel();
        var cts = new CancellationTokenSource();
        _saveDebounce = cts;

        try
        {
            await Task.Delay(delayMs, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                SaveNow();
            }
        }
        catch (OperationCanceledException)
        {
            // 后面的修改已经安排了新的保存，这次可以忽略。
        }
    }

    private void OnCommandsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        lock (_loadLock)
        {
            if (e.OldItems is not null)
            {
                foreach (CommandRule command in e.OldItems)
                {
                    Untrack(command);
                }
            }

            if (e.NewItems is not null)
            {
                foreach (CommandRule command in e.NewItems)
                {
                    Track(command);
                }
            }

            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (var command in _tracked.ToList())
                {
                    Untrack(command);
                }

                foreach (var command in Data.Commands)
                {
                    Track(command);
                }
            }
        }

        SaveDebounced();
    }

    private void Track(CommandRule command)
    {
        if (!_tracked.Add(command))
        {
            return;
        }

        command.PropertyChanged += OnCommandChanged;
        command.GroupIds.CollectionChanged += OnGroupIdsChanged;
    }

    private void Untrack(CommandRule command)
    {
        if (!_tracked.Remove(command))
        {
            return;
        }

        command.PropertyChanged -= OnCommandChanged;
        command.GroupIds.CollectionChanged -= OnGroupIdsChanged;
    }

    private void OnCommandChanged(object? sender, PropertyChangedEventArgs e) => SaveDebounced();

    private void OnGroupIdsChanged(object? sender, NotifyCollectionChangedEventArgs e) => SaveDebounced();
}
