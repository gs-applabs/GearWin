using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace OptimizerWpf.Views;

public interface IGameDetailPage
{
    void Move(int direction);
}

// One bounded presentation page over already-observed inventory.
// Mapping is lazy: no duplicate full-size row list and no additional I/O.
public sealed class GameDetailPage<TRow> : IGameDetailPage, INotifyPropertyChanged
{
    internal const int PageSize = 20;
    private Func<int, int, IReadOnlyList<TRow>>? _read;
    private int _count;
    private int _index;
    public IReadOnlyList<TRow> Rows { get; private set; } = Array.Empty<TRow>();
    public int PageCount => (_count + PageSize - 1) / PageSize;
    public string PageText => PageCount == 0 ? "0 / 0" : $"{_index + 1} / {PageCount}";
    public bool CanPrevious => _index > 0;
    public bool CanNext => _index + 1 < PageCount;
    public bool HasPages => PageCount > 1;

    internal void Reset<TSource>(IReadOnlyList<TSource>? items, Func<TSource, TRow> project)
    {
        _count = items?.Count ?? 0;
        _read = items == null ? null : (skip, take) =>
            items.Skip(skip).Take(take).Select(project).ToArray();
        _index = 0;
        Refresh();
    }

    internal void Clear()
    {
        _read = null;
        _count = _index = 0;
        Refresh();
    }

    public void Move(int direction)
    {
        if (PageCount == 0 || direction is not (-1 or 1)) return;
        var next = Math.Clamp(_index + direction, 0, PageCount - 1);
        if (next == _index) return;
        _index = next;
        Refresh();
    }

    private void Refresh()
    {
        Rows = _read?.Invoke(_index * PageSize, PageSize) ?? Array.Empty<TRow>();
        foreach (var name in new[] { nameof(Rows), nameof(PageCount), nameof(PageText),
            nameof(CanPrevious), nameof(CanNext), nameof(HasPages) })
            PropertyChanged?.Invoke(this, new(name));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
