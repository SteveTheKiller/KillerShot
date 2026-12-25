using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using KillerShot.Files;

namespace System.Windows.Data;

/// <summary>
/// WPF's sorted, filtered and grouped view of a list, as far as Files uses it. The kit's own view stands on the
/// table control's package, which KillerShot leaves out because it shows no tables (NO_TABLES).
/// </summary>
internal sealed class ListCollectionView : ObservableCollection<object>
{
    private readonly IEnumerable _source;
    private int _waiting;
    private bool _stale;

    public ListCollectionView(IEnumerable source)
    {
        _source = source;
        if (source is INotifyCollectionChanged changes) changes.CollectionChanged += SourceChanged;
        Refresh();
    }

    /// <summary>The language names sort in. None, as in a WPF view nobody gave one.</summary>
    public Globalization.CultureInfo? Culture => null;
    public IComparer? CustomSort { get; set { field = value; Refresh(); } }
    public Func<object, bool>? Filter { get; set { field = value; Refresh(); } }
    public Grouping GroupDescriptions => new(this);
    /// <summary>Files sorts by <see cref="CustomSort"/> alone, so there is nothing to clear and no way to add.</summary>
    public NoSorts SortDescriptions => default;
    private Func<object, object>? _group;

    /// <summary>Works everything out again, now or when the last <see cref="DeferRefresh"/> ends.</summary>
    public void Refresh()
    {
        if (_waiting > 0) { _stale = true; return; }
        _stale = false;
        IEnumerable<object> rows = _source.Cast<object>().Where(Shown);
        // Both keep the source's order among rows that compare alike.
        if (CustomSort is { } sort) rows = rows.OrderBy(row => row, Comparer<object>.Create(sort.Compare));
        if (_group is { } key) rows = rows.GroupBy(key).SelectMany(group => group);
        object[] order = [.. rows];
        Items.Clear();
        foreach (object row in order) Items.Add(row);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    /// <summary>Puts a row whose values changed where it belongs now. A row that is already there stays untouched.</summary>
    public void Place(object row)
    {
        if (_waiting > 0 || _group != null) { Refresh(); return; }
        int at = IndexOf(row);
        if (!Shown(row)) { if (at >= 0) RemoveAt(at); return; }
        if (at >= 0)
        {
            if ((at == 0 || Before(this[at - 1], row)) && (at == Count - 1 || Before(row, this[at + 1]))) return;
            RemoveAt(at);
        }
        int low = 0, high = Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (Before(this[middle], row)) low = middle + 1; else high = middle;
        }
        Insert(low, row);

        // Rows that compare alike keep the source's order, which is only looked up when two do.
        bool Before(object left, object right)
        {
            int order = CustomSort?.Compare(left, right) ?? 0;
            if (order != 0) return order < 0;
            if (_places == null)
            {
                _places = new(ReferenceEqualityComparer.Instance);
                _nextPlace = 0;
                foreach (object each in _source) _places[each] = _nextPlace++;
            }
            return _places[left] < _places[right];
        }
    }

    // Where each row stands in the source. Kept from one change to the next, or thousands of files with one date that
    // arrive in a full folder would each count the whole folder again. A row that leaves makes a gap, which harms nothing.
    private Dictionary<object, int>? _places;
    private int _nextPlace;

    private void KeepPlaces(NotifyCollectionChangedEventArgs e)
    {
        if (_places == null) return;
        switch (e)
        {
            case { Action: NotifyCollectionChangedAction.Add, NewItems: { } added } when e.NewStartingIndex + added.Count == (_source as ICollection)?.Count:
                foreach (object row in added) _places[row] = _nextPlace++;
                break;
            case { Action: NotifyCollectionChangedAction.Remove, OldItems: { } gone }:
                foreach (object row in gone) _places.Remove(row);
                break;
            default:
                _places = null;
                break;
        }
    }

    public IDisposable DeferRefresh() { _waiting++; return new Wait(this); }

    private bool Shown(object row) => Filter?.Invoke(row) ?? true;

    private void SourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        KeepPlaces(e);
        if (e.Action is not (NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove)) { Refresh(); return; }
        foreach (object row in e.OldItems ?? Array.Empty<object>()) if (_waiting > 0) Refresh(); else Remove(row);
        foreach (object row in e.NewItems ?? Array.Empty<object>()) Place(row);
    }

    /// <summary>What <see cref="DeferRefresh"/> hands out. Ending it twice counts once.</summary>
    private sealed class Wait(ListCollectionView view) : IDisposable
    {
        private bool _over;
        public void Dispose()
        {
            if (_over) return;
            _over = true;
            if (--view._waiting == 0 && view._stale) view.Refresh();
        }
    }

    public readonly struct NoSorts { public void Clear() { } }

    public readonly struct Grouping(ListCollectionView view)
    {
        public void Clear() => Use(null);
        public void Add(PropertyGroupDescription group) => Use(group.Key);
        private void Use(Func<object, object>? key) { view._group = key; view.Refresh(); }
    }
}

/// <summary>Keeps rows with the same date group together. The two groups there are get read without reflection, which a native build has none of.</summary>
internal sealed class PropertyGroupDescription(string property)
{
    internal Func<object, object> Key { get; } = property switch
    {
        nameof(FileEntry.ModifiedGroup) => row => ((FileEntry)row).ModifiedGroup,
        nameof(FileEntry.CreatedGroup) => row => ((FileEntry)row).CreatedGroup,
        _ => throw new ArgumentException("Files has no group called " + property + ".", nameof(property)),
    };
}

/// <summary>One shared view for each list, as WPF's default view is.</summary>
internal static class CollectionViewSource
{
    private static readonly ConditionalWeakTable<IEnumerable, ListCollectionView> Views = new();
    public static ListCollectionView GetDefaultView(IEnumerable source) => Views.GetValue(source, list => new(list));
}
