using System;
using System.Collections;
using System.Collections.Generic;

namespace Driftlanders.Core;

/// <summary>
/// A fixed book of definitions, each found by its key: the items, the blocks, the recipes and so on
/// all keep theirs in one of these (0.3). Entries stay in the order they were written, and a key
/// used twice is a mistake caught at start-up rather than one line quietly replacing another.
/// </summary>
/// <typeparam name="TKey">What an entry is found by. Keys are saved and sent over the network: only append, never renumber.</typeparam>
/// <typeparam name="TDef">The definition kept for each key.</typeparam>
public sealed class Catalog<TKey, TDef> : IReadOnlyCollection<TDef>
    where TKey : notnull
    where TDef : class
{
    readonly Dictionary<TKey, TDef> _byKey = new();
    readonly List<TDef> _inOrder = new();
    readonly Func<TDef, TKey> _keyOf;

    public Catalog(Func<TDef, TKey> keyOf, params TDef[] defs)
    {
        _keyOf = keyOf;
        foreach (var def in defs) Add(def);
    }

    void Add(TDef def)
    {
        var key = _keyOf(def);
        if (!_byKey.TryAdd(key, def)) throw new ArgumentException($"{typeof(TDef).Name} catalog: {key} is listed twice.");
        _inOrder.Add(def);
    }

    /// <summary>The definition for a key, or null for one this version doesn't know.</summary>
    public TDef? Find(TKey key) => _byKey.GetValueOrDefault(key);

    /// <summary>The definition for a key that must be there.</summary>
    public TDef Get(TKey key) => _byKey[key];

    public bool Has(TKey key) => _byKey.ContainsKey(key);

    /// <summary>Every definition, in the order written.</summary>
    public IReadOnlyList<TDef> All => _inOrder;

    public int Count => _inOrder.Count;
    public IEnumerator<TDef> GetEnumerator() => _inOrder.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
