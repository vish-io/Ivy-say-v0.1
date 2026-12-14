using IvySay;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The first thirty seconds, and the one offer the app is allowed to make unprompted.
///
/// Both of these are decisions about when to interrupt somebody, so they are worth pinning down:
/// a welcome screen that reappears is a nag, and an offer that repeats after being declined is
/// worse. These are pure functions on three booleans, which is exactly the kind of logic that
/// looks obviously right and is not.
/// </summary>
public class FirstRunTests
{
    [Fact]
    public void AFirstRunWithNoKeyAndNoPreferencesIsWelcomed()
    {
        Assert.True(FirstRun.IsWelcomeNeeded(keyExists: false, preferencesExist: false, alreadyWelcomed: false));
    }

    [Fact]
    public void AnExistingInstallIsNeverWelcomed()
    {
        // Somebody upgrading has a preferences file; they have used the app and do not need the
        // first-run screen. This is the case that matters most: a release that suddenly shows a
        // "Paste your key" screen to an existing user looks like the app lost their settings.
        Assert.False(FirstRun.IsWelcomeNeeded(keyExists: false, preferencesExist: true, alreadyWelcomed: false));
        Assert.False(FirstRun.IsWelcomeNeeded(keyExists: true, preferencesExist: true, alreadyWelcomed: false));
    }

    [Fact]
    public void TheWelcomeIsShownOnlyOnce()
    {
        Assert.False(FirstRun.IsWelcomeNeeded(keyExists: false, preferencesExist: false, alreadyWelcomed: true));
    }

    [Fact]
    public void ReviewModeIsOfferedOnlyAfterARecovery()
    {
        Assert.False(ReviewOffer.ShouldOffer(alreadyOffered: false, alreadyReviewing: false, hasRecoveredText: false));
        Assert.True(ReviewOffer.ShouldOffer(alreadyOffered: false, alreadyReviewing: false, hasRecoveredText: true));
    }

    [Fact]
    public void ReviewModeIsNotOfferedTwiceOrToSomebodyAlreadyUsingIt()
    {
        Assert.False(ReviewOffer.ShouldOffer(alreadyOffered: true, alreadyReviewing: false, hasRecoveredText: true));
        Assert.False(ReviewOffer.ShouldOffer(alreadyOffered: false, alreadyReviewing: true, hasRecoveredText: true));
    }
}
