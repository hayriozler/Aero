using System.Collections;

namespace Aero.Scanner.Mobile.Controls;

/// <summary>
/// Data grid built only from MAUI controls: a header row (tap a header to sort) above a virtualised CollectionView.
/// The grid scrolls horizontally when the columns are wider than the screen, so the header always lines up with the rows.
/// </summary>
public sealed class DataGrid : ContentView
{
    private const double _rowHeight = 44;
    private static readonly Color _headerBackground = Color.FromArgb("#263238");
    private static readonly Color _rowBackground = Color.FromArgb("#1E1E1E");
    private static readonly Color _selectedBackground = Color.FromArgb("#0D47A1");

    public static readonly BindableProperty SelectedItemProperty = BindableProperty.Create(
        nameof(SelectedItem), typeof(object), typeof(DataGrid),
        propertyChanged: static (b, _, _) => ((DataGrid)b).UpdateSelection());

    public static readonly BindableProperty ColumnsProperty = BindableProperty.Create(
        nameof(Columns), typeof(IReadOnlyList<GridColumn>), typeof(DataGrid),
        propertyChanged: static (b, _, _) => ((DataGrid)b).Rebuild());

    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(
        nameof(ItemsSource), typeof(IEnumerable), typeof(DataGrid),
        propertyChanged: static (b, _, _) => ((DataGrid)b).Refresh());

    public static readonly BindableProperty EmptyTextProperty = BindableProperty.Create(
        nameof(EmptyText), typeof(string), typeof(DataGrid), string.Empty,
        propertyChanged: static (b, _, n) => ((DataGrid)b)._emptyLabel.Text = (string?)n);

    private readonly CollectionView _rows;
    private readonly Label _emptyLabel;
    private readonly Grid _headerRow = new() { BackgroundColor = _headerBackground, HeightRequest = _rowHeight };
    private readonly Grid _layout;
    private Label[] _headerCells = [];
    private int _sortColumn = -1;
    private bool _sortDescending;
    // The CollectionView recycles row views; they are tracked so a selection change can repaint the live ones.
    private readonly List<WeakReference<GridRow>> _liveRows = [];

    /// <summary>Raised with the row object when a row is tapped.</summary>
    public event Action<object>? RowTapped;

    /// <summary>The highlighted row object (set by the page, usually after a tap).</summary>
    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public IReadOnlyList<GridColumn>? Columns
    {
        get => (IReadOnlyList<GridColumn>?)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public string EmptyText
    {
        get => (string)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    public DataGrid()
    {
        _emptyLabel = new Label
        {
            TextColor = Color.FromArgb("#78909C"),
            FontSize = 16,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, 32)
        };
        _rows = new CollectionView
        {
            SelectionMode = SelectionMode.None,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 1 },
            VerticalScrollBarVisibility = ScrollBarVisibility.Always,
            EmptyView = _emptyLabel
        };
        _layout = new Grid
        {
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)],
            RowSpacing = 1
        };
        _layout.Add(_headerRow, 0, 0);
        _layout.Add(_rows, 0, 1);

        // Vertical scrolling is the CollectionView's, horizontal scrolling the ScrollView's; the header sits inside the
        // ScrollView, so it follows the rows sideways and stays on top while the rows scroll up and down.
        Content = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            Content = _layout
        };
    }

    private void Rebuild()
    {
        var columns = Columns ?? [];
        _sortColumn = -1;

        _headerRow.Children.Clear();
        _headerRow.ColumnDefinitions.Clear();
        _headerCells = new Label[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            var index = i;
            _headerRow.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(columns[i].Width)));
            var cell = new Label
            {
                Text = columns[i].Header,
                TextColor = Colors.White,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(8, 0),
                VerticalOptions = LayoutOptions.Center,
                HorizontalTextAlignment = columns[i].Alignment,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => SortBy(index);
            cell.GestureRecognizers.Add(tap);
            _headerCells[i] = cell;
            _headerRow.Add(cell, i, 0);
        }

        _layout.WidthRequest = columns.Sum(c => c.Width);
        _liveRows.Clear();
        _rows.ItemTemplate = new DataTemplate(() =>
        {
            var row = new GridRow(columns, () => SelectedItem, tapped => RowTapped?.Invoke(tapped));
            _liveRows.Add(new WeakReference<GridRow>(row));
            return row;
        });
        Refresh();
    }

    private void UpdateSelection()
    {
        _liveRows.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var weak in _liveRows)
            if (weak.TryGetTarget(out var row)) row.UpdateSelection();
    }

    private void Refresh()
    {
        var items = ItemsSource?.Cast<object>().ToList() ?? [];
        if (_sortColumn >= 0 && Columns is { } columns && _sortColumn < columns.Count)
        {
            var column = columns[_sortColumn];
            items = (_sortDescending
                    ? items.OrderByDescending(r => column.Value(r), Comparer<object?>.Create(GridColumn.Compare))
                    : items.OrderBy(r => column.Value(r), Comparer<object?>.Create(GridColumn.Compare)))
                .ToList();
        }
        _rows.ItemsSource = items;
    }

    private void SortBy(int column)
    {
        _sortDescending = _sortColumn == column && !_sortDescending;
        _sortColumn = column;

        var columns = Columns!;
        for (var i = 0; i < _headerCells.Length; i++)
            _headerCells[i].Text = i == column
                ? $"{columns[i].Header} {(_sortDescending ? "▼" : "▲")}"
                : columns[i].Header;
        Refresh();
    }

    /// <summary>One row: a Grid with a fixed-width Label per column, filled from the bound row object.</summary>
    private sealed class GridRow : Grid
    {
        private readonly IReadOnlyList<GridColumn> _columns;
        private readonly Func<object?> _selected;
        private readonly Label[] _cells;

        public GridRow(IReadOnlyList<GridColumn> columns, Func<object?> selected, Action<object> tapped)
        {
            _columns = columns;
            _selected = selected;
            _cells = new Label[columns.Count];
            BackgroundColor = _rowBackground;
            HeightRequest = _rowHeight;

            for (var i = 0; i < columns.Count; i++)
            {
                ColumnDefinitions.Add(new ColumnDefinition(new GridLength(columns[i].Width)));
                _cells[i] = new Label
                {
                    TextColor = Colors.White,
                    FontSize = 14,
                    Padding = new Thickness(8, 0),
                    VerticalOptions = LayoutOptions.Center,
                    HorizontalTextAlignment = columns[i].Alignment,
                    LineBreakMode = LineBreakMode.TailTruncation
                };
                this.Add(_cells[i], i, 0);
            }

            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => { if (BindingContext is { } row) tapped(row); };
            GestureRecognizers.Add(tap);
        }

        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();
            if (BindingContext is not { } row) return;
            for (var i = 0; i < _cells.Length; i++)
                _cells[i].Text = _columns[i].Text(row);
            UpdateSelection();
        }

        public void UpdateSelection() =>
            BackgroundColor = BindingContext is { } row && ReferenceEquals(row, _selected()) ? _selectedBackground : _rowBackground;
    }
}
