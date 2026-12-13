using Granary.Core.Api.Profiles;
using Granary.Core.ViewModels;

namespace Granary.Tests.Profiles;

public sealed class ProfileItemViewModelTests
{
    private static readonly Uri PrefixedBase = new("https://nas.example/silo");

    [Theory]
    [InlineData("/avatars/presets/fox.png", "https://nas.example/silo/avatars/presets/fox.png")]
    [InlineData("/api/v2/artwork/avatars/7?exp=1767225600&sig=a%2Bb", "https://nas.example/silo/api/v2/artwork/avatars/7?exp=1767225600&sig=a%2Bb")]
    [InlineData("https://s3.example/avatars/7.webp?X-Amz-Signature=abc", "https://s3.example/avatars/7.webp?X-Amz-Signature=abc")]
    public void ResolveAvatarUrl_MakesTheUrlAbsolute(string avatarUrl, string expected)
    {
        var resolved = ProfileItemViewModel.ResolveAvatarUrl(avatarUrl, PrefixedBase);

        Assert.Equal(expected, resolved?.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("//cdn.example/avatar.png")]
    [InlineData("file:///C:/Users/avatar.png")]
    [InlineData("javascript:alert(1)")]
    public void ResolveAvatarUrl_IsNull_WhenAbsentOrNotHttp(string? avatarUrl)
    {
        Assert.Null(ProfileItemViewModel.ResolveAvatarUrl(avatarUrl, PrefixedBase));
    }

    // A preset is the server's own picture: one from any other place is not fetched at all, and the profile shows its
    // initials, as in Silo's apps. An older server's generated presets came from a third-party service; Granary asks only the
    // Silo server. An upload may lie elsewhere (presigned storage) and still shows.
    [Theory]
    [InlineData("https://api.dicebear.com/9.x/thumbs/svg?seed=Elena&size=128")]
    [InlineData("https://cdn.example/avatar-1.svg")]
    [InlineData("http://nas.example/silo/profile-avatars/avatar-1.svg")]
    [InlineData("https://nas.example:8443/profile-avatars/avatar-1.svg")]
    public void APresetFromAnywhereButTheServer_IsNotFetched(string avatarUrl)
    {
        var preset = ProfileItemViewModel.From(new Profile("7", "Elena", true, false, false, "preset:x", "preset", avatarUrl, "en", "en", "auto"), PrefixedBase);
        var upload = ProfileItemViewModel.From(new Profile("7", "Elena", true, false, false, null!, "upload", avatarUrl, "en", "en", "auto"), PrefixedBase);

        Assert.Null(preset.Avatar);
        Assert.False(preset.AvatarIsServerPreset);
        Assert.Equal(new Uri(avatarUrl), upload.Avatar?.Url);
    }

    // Only a preset the server offers may be drawn as SVG, and only from the server's own origin. Not an upload, and not a
    // preset from any other host.
    [Theory]
    [InlineData("preset", "/profile-avatars/avatar-1.svg", true)]
    [InlineData("preset", "https://nas.example/silo/profile-avatars/avatar-2.svg", true)]
    [InlineData("preset", "https://api.dicebear.com/9.x/thumbs/svg?seed=Elena&size=128", false)]
    [InlineData("preset", "https://cdn.example/avatar-1.svg", false)]
    [InlineData("preset", "http://nas.example/silo/profile-avatars/avatar-1.svg", false)]
    [InlineData("preset", "https://nas.example:8443/profile-avatars/avatar-1.svg", false)]
    [InlineData("upload", "/api/v2/artwork/profile-avatars/1/7/w256.webp?exp=1&sig=a", false)]
    [InlineData("upload", "https://api.dicebear.com/9.x/thumbs/svg?seed=Elena", false)]
    [InlineData(null, "/profile-avatars/avatar-1.svg", false)]
    public void OnlyThePresetsTheServerOffers_MayBeDrawnAsSvg(string? source, string avatarUrl, bool mayBeSvg)
    {
        var profile = new Profile("7", "Elena", true, false, false, "preset:avatar-1", source!, avatarUrl, "en", "en", "auto");

        var item = ProfileItemViewModel.From(profile, PrefixedBase);

        Assert.Equal(mayBeSvg, item.AvatarIsServerPreset);
    }

    // The picker's tile, the sidebar and Settings load the picture from one value, so a preset reaches each of them as one that
    // may be drawn as SVG.
    [Fact]
    public void Avatar_CarriesWhetherThePictureIsAServerPreset()
    {
        var preset = new Profile("7", "Elena", true, false, false, "preset:avatar-1", "preset", "/profile-avatars/avatar-1.svg", "en", "en", "auto");
        var upload = preset with { AvatarSource = "upload", AvatarUrl = "/api/v2/artwork/profile-avatars/1/7/w256.webp?exp=1&sig=a" };

        Assert.Equal(new AvatarImage(new Uri("https://nas.example/silo/profile-avatars/avatar-1.svg"), true) { Owner = "7" },
            ProfileItemViewModel.From(preset, PrefixedBase).Avatar);
        Assert.Equal(new AvatarImage(new Uri("https://nas.example/silo/api/v2/artwork/profile-avatars/1/7/w256.webp?exp=1&sig=a"), false) { Owner = "7" },
            ProfileItemViewModel.From(upload, PrefixedBase).Avatar);
        Assert.Null(ProfileItemViewModel.From(preset with { AvatarUrl = null }, PrefixedBase).Avatar);
    }

    [Theory]
    [InlineData("Laura Palmer", "LP")]
    [InlineData("tom", "T")]
    [InlineData("  mary   jane watson ", "MJ")]
    [InlineData("élodie dupont", "ÉD")]
    [InlineData("🦊 Fox", "🦊F")]
    [InlineData("", "")]
    public void Initials_AreTheFirstLettersOfAtMostTwoWords(string name, string expected)
    {
        var profile = new ProfileItemViewModel("p1", name, null, false, false, false);

        Assert.Equal(expected, profile.Initials);
    }

    // The web's getInitial (lib/text.ts), which its picker and Settings show without a picture.
    [Theory]
    [InlineData("laura palmer", "L")]
    [InlineData("  élodie", "É")]
    [InlineData("🦊 Fox", "🦊")]
    [InlineData("", "?")]
    public void Initial_IsTheNamesFirstLetter(string name, string expected)
    {
        Assert.Equal(expected, new ProfileItemViewModel("p1", name, null, false, false, false).Initial);
    }

    [Fact]
    public void AccessibleName_MentionsThePin()
    {
        var open = new ProfileItemViewModel("p1", "Laura", null, HasPin: false, IsPrimary: true, IsChild: false);
        var locked = open with { HasPin = true };

        Assert.Equal("Laura", open.AccessibleName);
        Assert.Equal("Laura (PIN protected)", locked.AccessibleName);
        Assert.Equal(locked.AccessibleName, locked.ToString());
        Assert.Equal("M", (locked with { Name = "mia" }).Initials);
    }
}
