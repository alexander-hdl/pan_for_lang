using PenForLang.Application;
using PenForLang.Reporting;

namespace PenForLang.Application.Tests;

/// <summary>Порты Application реализуемы тестовыми двойниками (ARCHITECTURE.md §7.10: ViewModel тестируются без окна).</summary>
public class PortsTests
{
    private sealed class FakeAudio : IAudioService
    {
        public List<(AudioKey Key, AudioChannel Channel)> Played { get; } = [];

        public Task PlayAsync(AudioKey key, AudioChannel channel, CancellationToken ct)
        {
            Played.Add((key, channel));
            return Task.CompletedTask;
        }

        public Task PreloadAsync(IReadOnlyCollection<AudioKey> keys, CancellationToken ct) => Task.CompletedTask;

        public void StopAll() => Played.Clear();
    }

    private sealed class InlineDispatcher : IUiDispatcher
    {
        public bool CheckAccess() => true;

        public void Post(Action action) => action();

        public Task InvokeAsync(Action action, CancellationToken ct)
        {
            action();
            return Task.CompletedTask;
        }
    }

    private sealed class FakePdf : IPdfRenderer
    {
        public Task RenderAsync(WorksheetDocument document, Stream output, CancellationToken ct) => output.WriteAsync(new byte[] { 1 }, ct).AsTask();
    }

    [Fact]
    public async Task AudioService_Fake_RecordsPlayback()
    {
        var audio = new FakeAudio();
        await ((IAudioService)audio).PlayAsync(new AudioKey("word/cat#v1"), AudioChannel.Speech, CancellationToken.None);
        Assert.Equal([(new AudioKey("word/cat#v1"), AudioChannel.Speech)], audio.Played);
    }

    [Fact]
    public async Task UiDispatcher_Fake_RunsAction()
    {
        int calls = 0;
        IUiDispatcher dispatcher = new InlineDispatcher();
        dispatcher.Post(() => calls++);
        await dispatcher.InvokeAsync(() => calls++, CancellationToken.None);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task PdfRenderer_Fake_WritesToStream()
    {
        using var stream = new MemoryStream();
        await ((IPdfRenderer)new FakePdf()).RenderAsync(new WorksheetDocument(), stream, CancellationToken.None);
        Assert.Equal(1, stream.Length);
    }
}
