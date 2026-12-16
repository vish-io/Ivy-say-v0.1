using IvySay;
using Xunit;

public class StreamingPcmBufferTests
{
    [Fact] public async Task StreamsOrderedChunksAndEndsWhenCompleted()
    {
        using var stream = new StreamingPcmBuffer();
        var read = Task.Run(() => { var buffer = new byte[2]; var result = new List<byte>(); int n; while ((n = stream.Read(buffer, 0, buffer.Length)) > 0) result.AddRange(buffer.Take(n)); return result.ToArray(); });
        stream.Append(new byte[] { 1, 2, 3, 4 }); stream.Append(new byte[] { 5, 6 }); stream.Complete();
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6 }, await read.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Throws<InvalidOperationException>(() => stream.Append(new byte[] { 0, 0 }));
    }
    [Fact] public void SpeechWrapperCanAttachAndReadLivePcm()
    {
        // Exercise the actual System.Speech adapter, which reads Length during attachment
        // and Position during reads. No installed recognizer or microphone is required.
        using var stream = new StreamingPcmBuffer();
        var type = typeof(System.Speech.Recognition.SpeechRecognitionEngine).Assembly.GetType("System.Speech.Internal.SapiInterop.SpAudioStreamWrapper", throwOnError: true)!;
        var format = new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000, System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono);
        var wrapper = Activator.CreateInstance(type, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new object[] { stream, format }, null)!;
        try
        {
            Assert.Equal(long.MaxValue, stream.Length);
            stream.Append(new byte[] { 1, 2, 3, 4 });
            var output = new byte[2];
            type.GetMethod("Read")!.Invoke(wrapper, new object[] { output, 2, IntPtr.Zero });
            Assert.Equal(new byte[] { 1, 2 }, output);
            Assert.Equal(2, stream.Position);
            Assert.Equal(2, stream.Seek(0, SeekOrigin.Current));
            Assert.Equal(2, stream.Seek(2, SeekOrigin.Begin));
            Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
            stream.Complete();
        }
        finally { ((IDisposable)wrapper).Dispose(); }
    }

    [Fact] public async Task DisposeReleasesBlockedReader()
    {
        var stream = new StreamingPcmBuffer();
        var waiting = Task.Run(() => stream.Read(new byte[4], 0, 4));
        stream.Dispose(); Assert.Equal(0, await waiting.WaitAsync(TimeSpan.FromSeconds(3)));
    }
}
