#nullable enable
using System;
using Content.Shared.Administration.Logs;
using NUnit.Framework;

namespace Content.Tests.Shared.Administration.Logs;

// FT14 class
[TestFixture]
[TestOf(typeof(LogStringHandler))]
public sealed class LogStringHandlerTests
{
    private static readonly Guid TestGuid = new("0f8fad5b-d9cb-469f-a165-70867728950e");

    // Admin logs take their handler the same way.
    private static string Format(ref LogStringHandler handler, out object? named)
    {
        handler.Values.TryGetValue("targetPlayerId", out named);
        return handler.ToStringAndClear();
    }

    [Test]
    public void GuidWithNameFormat()
    {
        var id = TestGuid;
        string? text = null;
        object? named = null;

        Assert.DoesNotThrow(() => text = Format($"player {id:targetPlayerId}", out named));

        Assert.Multiple(() =>
        {
            Assert.That(text, Is.EqualTo($"player {TestGuid}"));
            Assert.That(named, Is.EqualTo(TestGuid));
        });
    }

    [Test]
    public void GuidWithAlignmentAndNameFormat()
    {
        var id = TestGuid;
        string? text = null;
        object? named = null;

        Assert.DoesNotThrow(() => text = Format($"player {id,40:targetPlayerId}", out named));

        Assert.Multiple(() =>
        {
            Assert.That(text, Is.EqualTo($"player {TestGuid,40}"));
            Assert.That(named, Is.EqualTo(TestGuid));
        });
    }
}
