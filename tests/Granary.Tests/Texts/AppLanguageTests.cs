using System.Globalization;
using Granary.Core.Texts;

namespace Granary.Tests.Texts;

/// <summary>
/// Which language Granary shows, by Silo's rules (docs/architecture/i18n.md, "Choosing the language at runtime"; the web's
/// <c>lib/appLocale.ts</c>): the profile's <c>ui.app_language</c>, then Windows' preferred languages, then English, each
/// matched only against the languages that are enabled. The expected matches are what the web's
/// <c>matchShippedLanguage</c> gives.
/// </summary>
public sealed class AppLanguageTests
{
    private static readonly string[] AllEnabled =
    [
        "en", "es", "de", "fr", "pt-BR", "pt-PT", "nl", "it", "pl", "tr",
        "sv", "da", "nb", "fi", "cs", "hr", "hu", "ro", "sk", "sl",
        "ca", "lt", "lv", "et", "id", "ms", "vi", "el", "bg", "ru",
        "uk", "hi", "th", "ja", "ko", "zh-Hans", "zh-Hant", "ar", "he",
    ];

    [Theory]
    [InlineData("en", "en")]
    [InlineData("en-US", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("EN-us", "en")]
    [InlineData("en_US", "en")]
    [InlineData("eng-GB", "en")]
    [InlineData("ger-CH", "de")]
    [InlineData("heb-IL", "he")]
    [InlineData("arb-EG", "ar")]
    [InlineData("may-MY", "ms")]
    [InlineData("nob-NO", "nb")]
    [InlineData("nor", "nb")]
    [InlineData("mo-MD", "ro")]
    [InlineData("es-MX", "es")]
    [InlineData("es-419", "es")]
    [InlineData("de-AT", "de")]
    [InlineData("fr-CA", "fr")]
    [InlineData("pt", "pt-BR")]
    [InlineData("pt-PT", "pt-PT")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt_br", "pt-BR")]
    [InlineData("pt-AO", "pt-BR")]
    [InlineData("pt_Latn_PT", "pt-PT")]
    [InlineData("pt-620", "pt-PT")]
    [InlineData("por-PT", "pt-PT")]
    [InlineData("zh-TW", "zh-Hant")]
    [InlineData("zh-158", "zh-Hant")]
    [InlineData("cmn-Hant", "zh-Hant")]
    [InlineData("chi-HK", "zh-Hant")]
    [InlineData("zho-Hans-TW", "zh-Hans")]
    [InlineData("zh-HK", "zh-Hant")]
    [InlineData("zh-MO", "zh-Hant")]
    [InlineData("zh-Hant", "zh-Hant")]
    [InlineData("zh-Hant-CN", "zh-Hant")]
    [InlineData("zh-US", "zh-Hant")]
    [InlineData("ms-Latn-CC", "ms")]
    [InlineData("pt-pt", "pt-PT")]
    [InlineData("it", "it")]
    [InlineData("ko-KR", "ko")]
    [InlineData("nb-NO", "nb")]
    [InlineData("no", "nb")]
    [InlineData("no-NO", "nb")]
    [InlineData("iw-IL", "he")]
    [InlineData("in-ID", "id")]
    [InlineData("he-IL", "he")]
    [InlineData("hi-IN", "hi")]
    [InlineData("uk-UA", "uk")]
    [InlineData("el-GR", "el")]
    [InlineData("ru-RU", "ru")]
    [InlineData("th-TH", "th")]
    [InlineData("ja-JP", "ja")]
    [InlineData("ar-EG", "ar")]
    [InlineData("zh", "zh-Hans")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-SG", "zh-Hans")]
    [InlineData("zh-Hans", "zh-Hans")]
    [InlineData("zh-Hans-CN", "zh-Hans")]
    [InlineData("zh-hans-hk", "zh-Hans")]
    [InlineData("en-US-u-nu-arab", "en")]
    [InlineData("de-u-nu", "de")]
    [InlineData("de-1996", "de")]
    [InlineData("de-Latn-DE-1996-u-nu-latn", "de")]
    [InlineData("de-u-co-phonebk-x-priv", "de")]
    [InlineData("de-x-a", "de")]
    [InlineData("de-x-ab-u", "de")]
    public void ATag_MatchesTheShippedLanguageOfItsLanguageAndScript(string tag, string expected)
    {
        Assert.Equal(expected, AppLanguage.Match(tag));
    }

    [Theory]
    [InlineData("nn-NO")]
    [InlineData("ko-Latn")]
    [InlineData("pl-Cyrl")]
    [InlineData("ms-cc")]
    [InlineData("ms-166")]
    [InlineData("ara-Latn")]
    [InlineData("cmn-Latn")]
    [InlineData("nno-NO")]
    [InlineData("he-Latn")]
    [InlineData("ja-Latn")]
    [InlineData("ar-Latn")]
    [InlineData("zh-CHS")]
    [InlineData("x-foo")]
    [InlineData("")]
    [InlineData(null)]
    public void ATag_OfAnotherLanguageOrScript_MatchesNone(string? tag)
    {
        Assert.Null(AppLanguage.Match(tag));
    }

    [Theory]
    [InlineData("de-u")]
    [InlineData("de-DE-u")]
    [InlineData("zh-u")]
    [InlineData("de-a")]
    [InlineData("de-a-b")]
    [InlineData("de-x")]
    [InlineData("de-x-toolongsubtag")]
    [InlineData("de-u-nu-u-ca")]
    [InlineData("de-1996-1996")]
    [InlineData("de-1996-xy")]
    [InlineData("de-DE-xy")]
    [InlineData("de-DE-DE")]
    [InlineData("de-abc")]
    [InlineData("de--u")]
    public void AMalformedTag_MatchesNone_AsIntlLocaleRefusesIt(string tag)
    {
        // The web maximizes a tag with Intl.Locale, which throws for these, and then matches nothing (appLocale.ts,
        // maximized): an extension or private use without a subtag, a repeated singleton or variant, a stray subtag.
        Assert.Null(AppLanguage.Match(tag));
    }

    [Fact]
    public void TheProfilesLanguage_ComesFirst()
    {
        Assert.Equal("fr", AppLanguage.Resolve("fr", ["de-DE", "en-US"], AllEnabled));
    }

    [Fact]
    public void AStoredLanguageName_IsMatchedToo()
    {
        // As the web's canonicalLanguageTag reads a stored value (lib/languageTags.ts).
        Assert.Equal("pt-BR", AppLanguage.Resolve("Brazilian Portuguese", [], AllEnabled));
        Assert.Equal("de", AppLanguage.Resolve(" german ", [], AllEnabled));
    }

    [Fact]
    public void WithoutOne_TheFirstWindowsLanguageThatMatches_Wins()
    {
        Assert.Equal("de", AppLanguage.Resolve(null, ["is-IS", "de-DE", "fr-FR"], AllEnabled));
    }

    [Fact]
    public void AnUnmatchedProfileLanguage_FollowsWindows()
    {
        Assert.Equal("ja", AppLanguage.Resolve("nn-NO", ["ja-JP"], AllEnabled));
    }

    [Fact]
    public void ALanguageNotEnabled_IsPassedOver_WhereverItComesFrom()
    {
        string[] enabled = ["en", "de"];

        Assert.Equal("de", AppLanguage.Resolve("fr", ["es-ES", "de-CH"], enabled));
    }

    [Fact]
    public void EnglishInWindowsList_StopsTheSearch()
    {
        // The web takes English from the browser's list even before a later language with a catalog.
        Assert.Equal("en", AppLanguage.Resolve(null, ["en-GB", "de-DE"], AllEnabled));
    }

    [Fact]
    public void NothingThatMatches_IsEnglish()
    {
        Assert.Equal("en", AppLanguage.Resolve(null, ["is-IS", "nn-NO"], AllEnabled));
        Assert.Equal("en", AppLanguage.Resolve(null, [], []));
    }

    [Fact]
    public void EveryShippedLanguage_IsEnabled_AndRoundTripsThroughThePicker()
    {
        Assert.Equal(AllEnabled, AppLanguage.Enabled);
        foreach (string language in AllEnabled)
        {
            Assert.Equal(language, AppLanguage.Match(language));
            Assert.Equal(language, AppLanguage.Resolve(language, ["en-US"], AppLanguage.Enabled));
            Assert.Equal(language, AppLanguage.Resolve(null, [language, "en-US"], AppLanguage.Enabled));
            Assert.False(string.IsNullOrWhiteSpace(AppLanguage.Endonym(language)));
        }
    }

    [Fact]
    public void ATraditionalChineseChoice_SelectsTheTraditionalCatalog()
    {
        Assert.Equal("zh-Hant", AppLanguage.Resolve("Chinese (Traditional)", ["zh-CN"], AppLanguage.Enabled));
    }

    [Fact]
    public void TheShippedLanguages_AreTheWebs()
    {
        Assert.Equal(AllEnabled, AppLanguage.Shipped);
    }

    [Theory]
    [InlineData("en", "English")]
    [InlineData("es", "Español")]
    [InlineData("de", "Deutsch")]
    [InlineData("fr", "Français")]
    [InlineData("pt-BR", "Português (Brasil)")]
    [InlineData("pt-PT", "Português (Portugal)")]
    [InlineData("nb", "Norsk bokmål")]
    [InlineData("zh-Hant", "繁體中文")]
    [InlineData("he", "עברית")]
    [InlineData("ko", "한국어")]
    [InlineData("hi", "हिन्दी")]
    [InlineData("ja", "日本語")]
    [InlineData("zh-Hans", "简体中文")]
    [InlineData("ar", "العربية")]
    public void EveryShippedLanguage_IsNamedInItself_AsTheWebNamesIt(string tag, string expected)
    {
        // The web's SHIPPED_LANGUAGES endonyms: a fixed table, so every PC shows the same names whatever .NET's culture data
        // says ("português (Brasil)", "中文（简体）").
        Assert.Equal(expected, AppLanguage.Endonym(tag));
    }

    [Theory]
    [InlineData("es-MX")]
    [InlineData("pt")]
    [InlineData("nn")]
    [InlineData("")]
    public void ATagThatIsNoShippedLanguage_HasNoEndonym(string tag)
    {
        Assert.Null(AppLanguage.Endonym(tag));
    }

    [Theory]
    [InlineData("ar", true)]
    [InlineData("ar-SA", true)]
    [InlineData("en", false)]
    [InlineData("he", true)]
    [InlineData("he-IL", true)]
    [InlineData("fa", false)]
    public void ArabicAndHebrew_AreWrittenRightToLeft(string tag, bool expected)
    {
        // Among the shipped languages; the web's interfaceDirection.
        Assert.Equal(expected, AppLanguage.IsRightToLeft(tag));
    }

    [Theory]
    // Nothing chosen: Windows' regional format, whatever the language, as the web keeps the browser's own.
    [InlineData("en", null, "de-CH", "de-CH")]
    [InlineData("de", null, "en-US", "en-US")]
    // Chosen in the language of Windows' format: that format, so German on a Swiss Windows writes 1’234.
    [InlineData("de", "de", "de-CH", "de-CH")]
    [InlineData("en", "en", "en-GB", "en-GB")]
    // Chosen in another language: the chosen tag's own formats.
    [InlineData("de", "de", "en-US", "de")]
    [InlineData("en", "en-GB", "de-DE", "en-GB")]
    [InlineData("pt-BR", "pt", "en-US", "pt")]
    [InlineData("pt-PT", "pt-PT", "pt-BR", "pt-PT")]
    [InlineData("pt-PT", "por-620", "pt-BR", "pt-PT")]
    [InlineData("zh-Hant", "zh-TW", "zh-CN", "zh-TW")]
    [InlineData("zh-Hant", "cmn-TW", "zh-CN", "zh-TW")]
    [InlineData("zh-Hant", "zh-344", "zh-CN", "zh-HK")]
    [InlineData("de", "ger-CH", "en-US", "de-CH")]
    // A stored tag that did not pick the language (not enabled) leaves Windows' format.
    [InlineData("en", "fr", "de-DE", "de-DE")]
    public void DatesAndNumbers_FollowWindowsFormat_UnlessALanguageOfAnotherWasChosen(
        string language, string? stored, string windows, string expected)
    {
        // The web's resolveAppLocale: formatLocale is the stored tag only when the chosen language differs from the
        // runtime's, so nobody who did not choose sees a change.
        var formats = AppLanguage.FormatCulture(language, stored, CultureInfo.GetCultureInfo(windows));

        Assert.Equal(expected, formats.Name);
    }
}
