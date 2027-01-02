using Granary.Core.Playback;

namespace Granary.Tests.Playback;

public sealed class TrackLanguagesTests
{
    [Theory]
    [InlineData("ger", "de")]
    [InlineData("eng", "en")]
    [InlineData("por-BR", "pt-BR")]
    [InlineData("zh_Hans", "zh-Hans")]
    [InlineData("en-!!", "en")]
    [InlineData("und", null)]
    [InlineData("qqq", null)]
    [InlineData("klingon", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ATag_IsOneTheServerCanRead_OrNone(string? language, string? tag) => Assert.Equal(tag, TrackLanguages.Tag(language));
}
