using System;
using System.Collections.Generic;
using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class SafeEventsTests
{
    [Fact]
    public void ThrowingHandlerDoesNotStopTheOthers()
    {
        var ran = new List<string>();
        var errors = new List<Exception>();
        Action evt = () => ran.Add("a");
        evt += () => throw new InvalidOperationException("boom");
        evt += () => ran.Add("c");

        bool ok = SafeEvents.Raise(evt, errors.Add);

        Assert.False(ok);
        Assert.Equal(new[] { "a", "c" }, ran);
        Assert.Single(errors);
        Assert.Equal("boom", errors[0].Message);
    }

    [Fact]
    public void AllHandlersSucceedingReturnsTrue()
    {
        int n = 0;
        Action evt = () => n++;
        evt += () => n++;
        Assert.True(SafeEvents.Raise(evt, _ => throw new Exception("no error expected")));
        Assert.Equal(2, n);
    }

    [Fact]
    public void NoHandlersReturnsTrue() => Assert.True(SafeEvents.Raise(null, _ => { }));
}
