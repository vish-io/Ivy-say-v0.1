using IvySay;
using Xunit;

public class IvyVoiceTests
{
    [Fact] public void AllPhrasesAreShortBoundedAndTapered()
    {
        foreach (IvyMood mood in Enum.GetValues<IvyMood>())
        foreach (int variant in new[] { -2, 0, 2 })
        {
            var samples = IvyVoiceSynth.Render(mood, variant, 1);
            Assert.InRange(samples.Length, 1, IvyVoiceSynth.SampleRate);
            Assert.Equal(0, samples[0]); Assert.Equal(0, samples[^1]);
            Assert.True(samples.Max(s => Math.Abs((int)s)) <= 2200);
            Assert.Contains(samples, s => s != 0);
            Assert.Equal(samples, IvyVoiceSynth.Render(mood, variant, 1));
            Assert.All(IvyVoiceSynth.Render(mood, variant, 0), s => Assert.Equal(0, s));
        }
    }
    [Fact] public void VoiceSettingsDefaultToOptInAndRoundTrip()
    {
        var initial = new Preferences();
        Assert.False(initial.IvyVoiceEnabled); Assert.False(initial.IvyVoiceHover); Assert.False(initial.IvyVoiceIdle); Assert.False(initial.IvyVoiceQuiet);
        initial.IvyVoiceEnabled = true; initial.IvyVoiceHover = true; initial.IvyVoiceVolume = 37;
        var loaded = Preferences.ParseExisting(System.Text.Json.JsonSerializer.Serialize(initial));
        Assert.True(loaded.IvyVoiceEnabled); Assert.True(loaded.IvyVoiceHover); Assert.Equal(37, loaded.IvyVoiceVolume);
    }
    [Fact] public void PolicyBlocksDictationAndQuietEvenForPreviews()
    {
        Assert.False(IvyVoicePolicy.Allowed(true, true, false, true, true, false, true));
        Assert.False(IvyVoicePolicy.Allowed(false, true, true, true, true, false, true));
        Assert.True(IvyVoicePolicy.Allowed(false, false, false, false, false, false, true));
        Assert.False(IvyVoicePolicy.Allowed(false, false, false, true, true, false, false));
        Assert.False(IvyVoicePolicy.Allowed(false, true, false, true, false, true, false));
        Assert.True(IvyVoicePolicy.Allowed(false, true, false, true, true, true, false));
    }
    [Fact] public void IdleVoiceNeedsItsOwnOptInAndNeverOverridesQuietOrCapture()
    {
        Assert.False(IvyVoicePolicy.Allowed(false, true, false, true, true, false, false, false, true));
        Assert.True(IvyVoicePolicy.Allowed(false, true, false, false, false, false, false, true, true));
        Assert.False(IvyVoicePolicy.Allowed(true, true, false, true, true, false, false, true, true));
        Assert.False(IvyVoicePolicy.Allowed(false, true, true, true, true, false, false, true, true));
    }
    [Fact] public void ReactionsAreTiedToEventsAndNotRandom()
    {
        Assert.Equal(IvyMood.Surprised, IvyReactions.For(IvyReaction.Approach).Mood);
        Assert.Equal(IvyMood.Happy, IvyReactions.For(IvyReaction.Click).Mood);
        Assert.Equal(IvyMood.Playful, IvyReactions.For(IvyReaction.Moved).Mood);
        Assert.All(Enum.GetValues<IvyReaction>(), r => Assert.Equal(IvyReactions.For(r), IvyReactions.For(r)));
    }
    [Fact] public void QuietReactionsFireOnceAtEachThresholdAndOnReturn()
    {
        var idle = new IvyIdleReactions();
        Assert.Null(idle.Observe(59, true));
        Assert.Equal(IvyReaction.Quiet, idle.Observe(60, true));
        Assert.Null(idle.Observe(61, true));
        Assert.Equal(IvyReaction.LongQuiet, idle.Observe(180, true));
        Assert.Null(idle.Observe(240, true));
        Assert.Equal(IvyReaction.WelcomeBack, idle.Observe(0, true));
        Assert.Null(idle.Observe(1, true));
    }
    [Fact] public void UnavailableAndUnknownIdleNeverQueueReactions()
    {
        var idle = new IvyIdleReactions();
        Assert.Null(idle.Observe(60, false)); Assert.Null(idle.Observe(61, true));
        Assert.Null(idle.Observe(0, true));
        Assert.Null(idle.Observe(180, false)); Assert.Null(idle.Observe(181, true));
        Assert.Null(idle.Observe(0, true));
        Assert.Equal(IvyReaction.Quiet, idle.Observe(60, true));
        Assert.Null(idle.Observe(null, true)); Assert.Null(idle.Observe(0, true));
        Assert.Equal(IvyReaction.Quiet, idle.Observe(60, true));
        Assert.Null(idle.Observe(70, false)); Assert.Null(idle.Observe(0, true));
    }
}
