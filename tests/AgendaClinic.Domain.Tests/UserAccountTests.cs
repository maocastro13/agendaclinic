using AgendaClinic.Domain.Entities;
using FluentAssertions;

namespace AgendaClinic.Domain.Tests;

public class UserAccountTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 13, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void FifthFailedSignIn_LocksForFiveMinutes()
    {
        var user = new UserAccount();
        for (var i = 0; i < 4; i++)
        {
            user.RegisterFailedSignIn(Now);
        }

        user.IsLockedOut(Now).Should().BeFalse();
        user.RegisterFailedSignIn(Now);

        user.IsLockedOut(Now).Should().BeTrue();
        user.IsLockedOut(Now.AddMinutes(5)).Should().BeFalse("the lockout ends after five minutes");
    }

    [Fact]
    public void SuccessfulSignIn_ResetsTheCounter()
    {
        var user = new UserAccount();
        user.RegisterFailedSignIn(Now);
        user.RegisterFailedSignIn(Now);

        user.RegisterSuccessfulSignIn(Now);

        user.FailedSignInCount.Should().Be(0);
        user.LastSignInUtc.Should().Be(Now);
    }
}
