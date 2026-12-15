using System;
using System.Collections.Generic;

namespace Driftlanders.Client;

/// <summary>
/// Makes the picture side of a thing in the rules (0.3): one view per kind of block or creature, made the first time
/// it is asked for and kept. Views are registered by the class of the thing they draw, and the nearest registered
/// class up the family tree wins: a Grub Root with no view of its own gets the one for loose blocks.
/// <para>To give a new family its own look: write its view class and add one <see cref="For{T}"/> line where the
/// factory is built.</para>
/// </summary>
public sealed class ViewFactory<TModel, TView> where TModel : class where TView : class
{
    readonly Dictionary<Type, Func<TModel, TView>> _makers = new();
    readonly Dictionary<object, TView> _made = new();
    readonly Func<TModel, object> _keyOf;

    /// <param name="keyOf">What shares one view: the thing itself (blocks: one object per kind) or its class (creatures).</param>
    public ViewFactory(Func<TModel, object> keyOf) => _keyOf = keyOf;

    /// <summary>Things of class <typeparamref name="T"/> (and its subclasses without a view of their own) are drawn by what <paramref name="make"/> returns.</summary>
    public ViewFactory<TModel, TView> For<T>(Func<T, TView> make) where T : TModel
    {
        if (!_makers.TryAdd(typeof(T), m => make((T)m))) throw new ArgumentException($"{typeof(T).Name} already has a view.");
        return this;
    }

    public bool Knows(TModel model) => MakerFor(model.GetType()) != null;

    /// <summary>The view of this thing. Throws if neither its class nor any class above it has one.</summary>
    public TView Of(TModel model)
    {
        var key = _keyOf(model);
        if (_made.TryGetValue(key, out var view)) return view;
        var make = MakerFor(model.GetType()) ?? throw new KeyNotFoundException($"No view for {model.GetType().Name}.");
        return _made[key] = make(model);
    }

    Func<TModel, TView>? MakerFor(Type? type)
    {
        for (; type != null; type = type.BaseType)
            if (_makers.TryGetValue(type, out var make)) return make;
        return null;
    }
}
