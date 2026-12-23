using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace IvySay.Tests;

/// <summary>
/// The two recovery paths this change is about: leaving a working dictation without knowing the
/// context menu, and keeping the words after insertion failed. These are markup and source tests
/// because CI has no desktop; the UI smoke run is the rendered check.
/// </summary>
public class FailureRecoveryTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "IvySay", "LivingIvyTheme.xaml"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));

    [Fact]
    public void RetryReplacementAndUncertainTranscriptAreGuarded()
    {
        string code = Read("IvySay/MainWindow.xaml.cs");
        int prompt = code.IndexOf("IvyDialog.ConfirmDiscardForNewRecording()", StringComparison.Ordinal);
        int identity = code.IndexOf("ReferenceEquals(failedAudio.Live(DateTimeOffset.UtcNow), waiting)", prompt, StringComparison.Ordinal);
        int clear = code.IndexOf("failedAudio.Clear();", identity, StringComparison.Ordinal);
        int stop = code.IndexOf("return;", clear, StringComparison.Ordinal);
        int begin = code.IndexOf("if (!session.TryBegin())", stop, StringComparison.Ordinal);
        Assert.True(prompt >= 0 && identity > prompt && clear > identity && stop > clear && begin > stop);
        Assert.Contains("if (retried && (retryDiscarded || !RetryStillAvailable())) return;", code);
        Assert.Contains("SaveRecovery(raw, captureReview, false);", code);
        Assert.Contains("RecoverLast();", code);
        Assert.Contains("if (retried && !RetryStillAvailable()) { recoverableText = null; return; }", code);
        Assert.Contains("TranscriptionSetup.IsReady(failed.Settings, KeyStore.Exists)", code);
        Assert.Contains("!failed.WasCommand && await RetryTargetMatchesAsync(failed.TargetRuntimeId", code);
        Assert.Contains("current.RuntimeId.SequenceEqual(expectedId)", code);
        Assert.Contains("if (retryDiscarded || !RetryStillAvailable()) { recoverableText = null; return; }", code);
    }

    [Fact]
    public void WorkingPillOffersAVisibleCancelThatDoesNotTakeFocus()
    {
        var doc = XDocument.Parse(Read("IvySay/MainWindow.xaml"));
        var cancel = doc.Descendants().Single(e => (string?)e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "CancelButton");
        Assert.Equal("CancelProcessing", (string?)cancel.Attribute("Click"));
        Assert.Equal("False", (string?)cancel.Attribute("Focusable"));
        Assert.Equal("False", (string?)cancel.Attribute("IsTabStop"));
        Assert.Equal("Cancel processing", (string?)cancel.Attribute("ToolTip"));
        Assert.Equal("Cancel processing", (string?)cancel.Attribute("AutomationProperties.Name"));
        Assert.Contains("Stops this dictation", (string?)cancel.Attribute("AutomationProperties.HelpText") ?? "");

        string code = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("CancelButton.Visibility = processing ? Visibility.Visible : Visibility.Collapsed;", code);
        Assert.Contains("CancelButton.IsEnabled = false;", code);
        Assert.Contains("recordingCancellation?.Cancel();", code);
        Assert.Contains("SetStatus(\"Couldn't finish that\", message, PillState.Problem);", code);
    }

    [Fact]
    public void RecoveryWindowMakesCopyThePrimaryActionAndConfirmsIt()
    {
        var doc = XDocument.Parse(Read("IvySay/RecoveryWindow.xaml"));
        var copy = doc.Descendants().Single(e => (string?)e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "CopyButton");
        Assert.Equal("Copy words", (string?)copy.Attribute("Content"));
        Assert.Contains("PrimaryButton", (string?)copy.Attribute("Style") ?? "");
        var close = doc.Descendants().Single(e => (string?)e.Attribute("Content") == "Close" && e.Name.LocalName == "Button");
        Assert.Contains("QuietButton", (string?)close.Attribute("Style") ?? "");
        var state = doc.Descendants().Single(e => (string?)e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "CopyState");
        Assert.Equal("Polite", (string?)state.Attribute("AutomationProperties.LiveSetting"));

        string code = Read("IvySay/RecoveryWindow.xaml.cs");
        Assert.Contains("SetCopyState(\"Copied. Paste it where you need it.\");", code);
        Assert.Contains("RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);", code);
        Assert.Contains("Explanation.Text = explanation;", code);
    }

    [Fact]
    public void RecoveryNeverClaimsNothingWasTypedAfterAPartialInsert()
    {
        string code = Read("IvySay/RecoveryWindow.xaml.cs");
        Assert.Contains("bool typed = mayHaveTyped ?? explanation.Contains(\"already\", StringComparison.OrdinalIgnoreCase);", code);
        Assert.Contains("Some text may already be there. Check the app, then copy what is missing.", code);
        Assert.Contains("Nothing was typed. Your words are here to copy.", code);
        Assert.DoesNotContain("Nothing was typed. Copy it, or try again.", Read("IvySay/RecoveryWindow.xaml"));
    }

    [Fact]
    public void FocusUsesInkSoItStaysVisibleOnAFilledAmberButton()
    {
        string theme = Read("IvySay/LivingIvyTheme.xaml");
        var focus = Regex.Match(theme, "Property=\"IsKeyboardFocused\" Value=\"True\">(?<body>.*?)</Trigger>", RegexOptions.Singleline);
        Assert.True(focus.Success, "The base button has no keyboard-focus trigger");
        Assert.Contains("Property=\"BorderBrush\" Value=\"{StaticResource foreground}\"", focus.Groups["body"].Value);
        Assert.Contains("Property=\"BorderThickness\" Value=\"2\"", focus.Groups["body"].Value);
        Assert.DoesNotContain("Property=\"BorderBrush\" Value=\"{StaticResource ring}\"", focus.Groups["body"].Value);
    }

    [Fact]
    public void RecoveryFailuresKeepTheOriginalAndRetryChecksRetention()
    {
        string code = Read("IvySay/MainWindow.xaml.cs");
        Assert.Contains("Couldn't open recovery", code);
        Assert.Contains("if (retried && (retryDiscarded || !RetryStillAvailable())) return;", code);
        Assert.Contains("retried ? null : PlaybackPrivacy.ForWindow(wav, preRollUsed)", code);
        Assert.Contains("wParam.ToInt32() == menuHotkeyId", code);
        Assert.Contains("The recording remains in memory until its original expiry", code);
        Assert.Contains("Couldn't copy. Your text is still here", Read("IvySay/RecoveryWindow.xaml.cs"));
    }
}
