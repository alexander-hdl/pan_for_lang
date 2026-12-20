using PenForLang.Application;
using PenForLang.Core;

namespace PenForLang.Application.Tests;

/// <summary>Контракты Application, которые можно проверить без реализаций.</summary>
public class PortsTests
{
    [Fact]
    public void AudioKey_LivesInCore_NotInApplication() =>
        Assert.Equal("PenForLang.Core", typeof(AudioKey).Assembly.GetName().Name);

    [Fact]
    public void AudioKey_SerializesAsPlainString_WithoutVoiceSuffix()
    {
        string json = System.Text.Json.JsonSerializer.Serialize(new AudioKey("word/cat"));
        Assert.Equal("\"word/cat\"", json);
        Assert.Equal(new AudioKey("word/cat"), System.Text.Json.JsonSerializer.Deserialize<AudioKey>(json));
    }

    [Fact]
    public void Ports_AreInterfacesWithoutImplementationsInApplication()
    {
        // Application объявляет только порты: реализации — Platform.Windows (аудио) и Infrastructure (PDF, БД).
        Type[] ports = [typeof(IAudioService), typeof(IPdfRenderer), typeof(IUiDispatcher)];
        Assert.All(ports, t => Assert.True(t.IsInterface));
        Assert.DoesNotContain(typeof(IAudioService).Assembly.GetTypes(), t => t.IsClass && ports.Any(p => p.IsAssignableFrom(t)));
    }
}
