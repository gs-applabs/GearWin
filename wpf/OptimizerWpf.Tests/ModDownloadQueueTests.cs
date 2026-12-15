using System;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class ModDownloadQueueTests
{
    private static ModDownloadQueue.Item Item(string id, char hash = 'A', long bytes = 1024,
        string cache = @"C:\ModCache", string game = @"C:\Games\Example") =>
        new(new ModDownloadPlan.Package(id, "1.0", $"https://mods.example.org/{id}.zip",
            new string(hash, 64), bytes, Array.Empty<ModDownloadPlan.Requirement>()),
            "mods.example.org", cache, game);

    [Fact]
    public void QueuePreservesOrderAndRequiresMatchingHeadToRemove()
    {
        var queue = new ModDownloadQueue();
        queue.Enqueue(Item("one"));
        queue.Enqueue(Item("two", 'B'));
        Assert.Equal(2048, queue.Bytes);
        Assert.False(queue.RemoveFirst(queue.Pending[1]));
        Assert.True(queue.RemoveFirst(queue.Pending[0]));
        Assert.Equal("two", Assert.Single(queue.Pending).Package.Id);
        Assert.Equal(1024, queue.Bytes);
        queue.Clear();
        Assert.Empty(queue.Pending);
    }

    [Fact]
    public void RejectsSameCacheDigestOrIdentityConflict()
    {
        var queue = new ModDownloadQueue();
        queue.Enqueue(Item("one"));
        Assert.Throws<InvalidDataException>(() => queue.Enqueue(Item("two")));
        Assert.Throws<InvalidDataException>(() => queue.Enqueue(Item("one", 'B')));
        Assert.Single(queue.Pending);
    }

    [Fact]
    public void EnforcesByteBudgetAndCount()
    {
        var queue = new ModDownloadQueue();
        for (int i = 0; i < 8; i++)
            queue.Enqueue(Item("p" + i, (char)('0' + i), ModPackagePreflight.MaxArchiveBytes));
        Assert.Equal(ModPackagePreflight.MaxTotalBytes, queue.Bytes);
        Assert.Throws<InvalidDataException>(() => queue.Enqueue(Item("overflow", 'A')));
        queue.Clear();
        for (int i = 0; i < ModDownloadQueue.MaxItems; i++)
            queue.Enqueue(Item("p" + i, "0123456789ABCDEF"[i]));
        Assert.Throws<InvalidDataException>(() => queue.Enqueue(Item("overflow", 'A')));
        Assert.Equal(ModDownloadQueue.MaxItems, queue.Pending.Count);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Games")]
    [InlineData(@"C:\Games\Example")]
    [InlineData(@"C:\Games\Example\Cache")]
    [InlineData("relative")]
    public void RejectsNonSeparateCache(string cache) =>
        Assert.Throws<InvalidDataException>(() => ModDownloadQueue.Validate(Item("one", cache: cache)));

    [Fact]
    public void RejectsUnapprovedHost()
    {
        var item = Item("one") with { Host = "different.example.org" };
        Assert.Throws<InvalidDataException>(() => ModDownloadQueue.Validate(item));
    }
}
