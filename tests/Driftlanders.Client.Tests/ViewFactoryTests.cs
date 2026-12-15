using System;
using System.Collections.Generic;
using Driftlanders.Client;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Client.Tests;

public class ViewFactoryTests
{
    static ViewFactory<BlockType, string> Names() => new ViewFactory<BlockType, string>(type => type)
        .For<CoreBlock>(b => "core " + b.Name)
        .For<LooseBlock>(b => "loose " + b.Name);

    [Fact]
    public void A_thing_gets_the_view_registered_for_its_class()
    {
        Assert.Equal("core " + BlockCatalog.OakLog.Name, Names().Of(BlockCatalog.OakLog));
    }

    [Fact]
    public void A_subclass_without_a_view_of_its_own_gets_its_parents()
    {
        var views = Names();
        Assert.StartsWith("loose ", views.Of(BlockCatalog.GrubRoot));
        views.For<PlantBlock>(b => "plant " + b.Name);
        Assert.StartsWith("plant ", views.Of(BlockCatalog.GrubSprout));
    }

    [Fact]
    public void A_view_is_made_once_and_kept()
    {
        int made = 0;
        var views = new ViewFactory<BlockType, object>(type => type).For<CoreBlock>(_ => { made++; return new object(); });
        Assert.Same(views.Of(BlockCatalog.OakLog), views.Of(BlockCatalog.OakLog));
        views.Of(BlockCatalog.OakBeam);
        Assert.Equal(2, made);
    }

    [Fact]
    public void Things_can_share_a_view_by_class()
    {
        var views = new ViewFactory<BlockType, object>(type => type.GetType()).For<CoreBlock>(_ => new object());
        Assert.Same(views.Of(BlockCatalog.OakLog), views.Of(BlockCatalog.StonePillar));
    }

    [Fact]
    public void Asking_for_something_with_no_view_or_registering_twice_is_an_error()
    {
        var views = Names();
        Assert.False(views.Knows(BlockCatalog.Torch));
        Assert.Throws<KeyNotFoundException>(() => views.Of(BlockCatalog.Torch));
        Assert.Throws<ArgumentException>(() => views.For<CoreBlock>(_ => "again"));
    }
}
