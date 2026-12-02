using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MailIsland.Controls;

/// <summary>
/// 左边列表、右边详情。窗口变窄时只显示其中一边，详情页带返回按钮。
/// 行为参考 ClassIsland 自动化页，但这是插件自己的轻量实现。
/// </summary>
public partial class ListDetailView : UserControl
{
    public static readonly StyledProperty<object?> LeftContentProperty =
        AvaloniaProperty.Register<ListDetailView, object?>(nameof(LeftContent));

    public static readonly StyledProperty<object?> RightContentProperty =
        AvaloniaProperty.Register<ListDetailView, object?>(nameof(RightContent));

    public static readonly StyledProperty<object?> TitleElementProperty =
        AvaloniaProperty.Register<ListDetailView, object?>(nameof(TitleElement));

    public static readonly StyledProperty<bool> IsPanelOpenedProperty =
        AvaloniaProperty.Register<ListDetailView, bool>(nameof(IsPanelOpened));

    public static readonly StyledProperty<double> MinCompressWidthProperty =
        AvaloniaProperty.Register<ListDetailView, double>(nameof(MinCompressWidth), 800.0);

    public static readonly StyledProperty<bool> IsCompressedModeProperty =
        AvaloniaProperty.Register<ListDetailView, bool>(nameof(IsCompressedMode));

    public object? LeftContent
    {
        get => GetValue(LeftContentProperty);
        set => SetValue(LeftContentProperty, value);
    }

    public object? RightContent
    {
        get => GetValue(RightContentProperty);
        set => SetValue(RightContentProperty, value);
    }

    public object? TitleElement
    {
        get => GetValue(TitleElementProperty);
        set => SetValue(TitleElementProperty, value);
    }

    public bool IsPanelOpened
    {
        get => GetValue(IsPanelOpenedProperty);
        set => SetValue(IsPanelOpenedProperty, value);
    }

    public double MinCompressWidth
    {
        get => GetValue(MinCompressWidthProperty);
        set => SetValue(MinCompressWidthProperty, value);
    }

    public bool IsCompressedMode
    {
        get => GetValue(IsCompressedModeProperty);
        set => SetValue(IsCompressedModeProperty, value);
    }

    public ListDetailView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateLayoutState();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPanelOpenedProperty ||
            change.Property == MinCompressWidthProperty)
        {
            UpdateLayoutState();
        }
    }

    private void OnRootSizeChanged(object? sender, SizeChangedEventArgs e) => UpdateLayoutState();

    private void OnBackClick(object? sender, RoutedEventArgs e) => IsPanelOpened = false;

    private void UpdateLayoutState()
    {
        if (Root is null || LeftPresenter is null || RightHost is null || BackButton is null)
        {
            return;
        }

        var compressed = Bounds.Width > 0 && Bounds.Width <= MinCompressWidth;
        IsCompressedMode = compressed;

        if (!compressed)
        {
            Root.ColumnDefinitions = new ColumnDefinitions("340,*");
            LeftPresenter.IsVisible = true;
            RightHost.IsVisible = true;
            Grid.SetColumn(LeftPresenter, 0);
            Grid.SetColumnSpan(LeftPresenter, 1);
            Grid.SetColumn(RightHost, 1);
            Grid.SetColumnSpan(RightHost, 1);
            BackButton.IsVisible = false;
            return;
        }

        Root.ColumnDefinitions = new ColumnDefinitions("*");
        BackButton.IsVisible = true;

        if (IsPanelOpened)
        {
            LeftPresenter.IsVisible = false;
            RightHost.IsVisible = true;
            Grid.SetColumn(RightHost, 0);
            Grid.SetColumnSpan(RightHost, 1);
        }
        else
        {
            LeftPresenter.IsVisible = true;
            RightHost.IsVisible = false;
        }
    }
}
