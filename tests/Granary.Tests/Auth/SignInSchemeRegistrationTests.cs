using Granary.Core.Auth.External;

namespace Granary.Tests.Auth;

/// <summary>When Granary writes the registration of Silo's sign-in redirect, and when it leaves it alone.</summary>
public sealed class SignInSchemeRegistrationTests
{
    private const string Installed = @"C:\Users\someone\AppData\Local\Granary\current\Granary.exe";
    private const string OldInstall = @"C:\Programs\old\Granary.exe";

    private static RegistryKeySnapshot Key(IEnumerable<(string Name, object? Value)>? values = null, IEnumerable<(string Name, RegistryKeySnapshot Key)>? subKeys = null) =>
        RegistryKeySnapshot.Of((values ?? []).Select(v => KeyValuePair.Create(v.Name, v.Value)), (subKeys ?? []).Select(s => KeyValuePair.Create(s.Name, s.Key)));

    // What Granary writes for exePath, with what a test adds to it.
    private static RegistryKeySnapshot Granarys(string exePath, string? command = null, string? mark = null,
        (string, object?)[]? moreValues = null, (string, RegistryKeySnapshot)[]? moreSubKeys = null,
        (string, object?)[]? moreShellValues = null, (string, RegistryKeySnapshot)[]? moreOpenSubKeys = null,
        (string, object?)[]? moreCommandValues = null)
    {
        var commandKey = Key([("", command ?? SignInSchemeRegistration.CommandFor(exePath)), .. moreCommandValues ?? []]);
        var open = Key(subKeys: [("command", commandKey), .. moreOpenSubKeys ?? []]);
        var shell = Key(moreShellValues ?? [], [("open", open)]);
        return Key(
            [("", "URL:Silo sign-in"), (SignInSchemeRegistration.UrlProtocolName, ""), (SignInSchemeRegistration.MarkName, mark ?? exePath), .. moreValues ?? []],
            [("DefaultIcon", Key([("", SignInSchemeRegistration.IconFor(exePath))])), ("shell", shell), .. moreSubKeys ?? []]);
    }

    private static RegistryKeySnapshot Others(string command) =>
        Key([("", "URL:Other"), (SignInSchemeRegistration.UrlProtocolName, "")],
            [("shell", Key(subKeys: [("open", Key(subKeys: [("command", Key([("", command)]))]))]))]);

    private static SignInSchemeAction Decide(RegistryKeySnapshot? key, bool readable = true) =>
        SignInSchemeRegistration.Decide(key, readable, Installed);

    [Fact]
    public void NoRegistration_IsWritten()
    {
        Assert.Equal(SignInSchemeAction.Write, Decide(null));
    }

    [Fact]
    public void AKeyThatCannotBeRead_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(null, readable: false));
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Granarys(Installed), readable: false));
    }

    [Fact]
    public void ThisGranarysOwnRegistration_IsKept()
    {
        Assert.Equal(SignInSchemeAction.Keep, Decide(Granarys(Installed)));
    }

    [Fact]
    public void AnotherInstallsOwnRegistration_IsTakenOver()
    {
        Assert.Equal(SignInSchemeAction.Write, Decide(Granarys(OldInstall)));
    }

    [Fact]
    public void ACommandAnotherProgramRewroteUnderAStaleMark_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Granarys(OldInstall, command: "\"C:\\Programs\\Other\\Other.exe\" \"%1\"")));
    }

    [Fact]
    public void AnotherProgramsRegistration_IsLeftAlone_EvenNamedGranary_OrGone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Others("\"C:\\Programs\\Other\\Other.exe\" \"%1\"")));
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Others("\"C:\\Programs\\other\\Granary.exe\" \"%1\"")));
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Others("\"D:\\gone\\Other.exe\" \"%1\"")));
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Others("firefox.exe")));
    }

    [Fact]
    public void GranarysWithoutUrlProtocol_IsWrittenAgain()
    {
        var withoutUrlProtocol = Granarys(Installed);
        var values = new Dictionary<string, object?>(withoutUrlProtocol.Values, StringComparer.OrdinalIgnoreCase);
        values.Remove(SignInSchemeRegistration.UrlProtocolName);

        Assert.Equal(SignInSchemeAction.Write, Decide(withoutUrlProtocol with { Values = values }));
        values[SignInSchemeRegistration.UrlProtocolName] = "x";
        Assert.Equal(SignInSchemeAction.Write, Decide(withoutUrlProtocol with { Values = values }));
    }

    [Fact]
    public void AHalfWrittenKey_IsLeftAlone_WhichIsWhyAFailedWriteRemovesIt()
    {
        // What a write cut off after the command would leave: no mark, so not Granary's own (WindowsSignInScheme removes it).
        var commandOnly = Key(subKeys: [("shell", Key(subKeys: [("open", Key(subKeys: [("command", Key([("", SignInSchemeRegistration.CommandFor(Installed))]))]))]))]);

        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(commandOnly));
    }

    [Fact]
    public void AnEmptyKey_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Key()));
    }

    [Fact]
    public void ARegistrationWithOnlyDelegateExecute_IsLeftAlone()
    {
        var delegated = Key([(SignInSchemeRegistration.UrlProtocolName, ""), (SignInSchemeRegistration.MarkName, Installed)],
            [("shell", Key(subKeys: [("open", Key(subKeys: [("command", Key([("DelegateExecute", "{00000000-0000-0000-0000-000000000001}")]))]))]))]);

        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(delegated));
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Granarys(Installed, moreCommandValues: [("DelegateExecute", "{x}")])));
    }

    [Fact]
    public void GranarysWithDdeExec_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Granarys(Installed, moreOpenSubKeys: [("ddeexec", Key([("", "[open]")]))])));
    }

    [Fact]
    public void GranarysWithADefaultVerbOrAnotherVerb_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Granarys(Installed, moreShellValues: [("", "runas")])));
        var withOtherVerb = Granarys(Installed);
        var shell = withOtherVerb.SubKeys["shell"];
        var widened = withOtherVerb with
        {
            SubKeys = new Dictionary<string, RegistryKeySnapshot>(withOtherVerb.SubKeys, StringComparer.OrdinalIgnoreCase)
            {
                ["shell"] = shell with
                {
                    SubKeys = new Dictionary<string, RegistryKeySnapshot>(shell.SubKeys, StringComparer.OrdinalIgnoreCase) { ["runas"] = Key() },
                },
            },
        };
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(widened));
    }

    [Fact]
    public void GranarysWithLeftovers_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Granarys(Installed, moreValues: [("EditFlags", 2)])));
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Granarys(Installed, moreSubKeys: [("Application", Key())])));
    }

    [Theory]
    [InlineData("C:\\Programs\\Other.exe\t%1")]
    [InlineData("\"C:\\Programs\\Oth|er.exe\" \"%1\"")]
    [InlineData("\"C:\\Programs\\Oth<er.exe\" \"%1\"")]
    [InlineData("\"C:\\Programs\\Other?.exe\" \"%1\"")]
    [InlineData("\"C:\\Programs\\Other*.exe\" \"%1\"")]
    [InlineData("C:\\Program Files\\Other\\Other.exe \"%1\"")]
    [InlineData("\"\" \"%1\"")]
    public void ACommandWhoseProgramIsNotCertain_HasNoProgram(string command)
    {
        Assert.Null(SignInSchemeRegistration.ProgramOf(command));
        // Not even under Granary's mark for that text.
        Assert.Equal(SignInSchemeAction.LeaveTaken, Decide(Granarys(Installed, command: command)));
    }

    [Fact]
    public void Uninstalling_RemovesOnlyThisInstallsOwnRegistration()
    {
        Assert.True(SignInSchemeRegistration.IsThisInstalls(Granarys(Installed), Installed));
        Assert.False(SignInSchemeRegistration.IsThisInstalls(Granarys(OldInstall), Installed));
        Assert.False(SignInSchemeRegistration.IsThisInstalls(Granarys(Installed, moreCommandValues: [("DelegateExecute", "{x}")]), Installed));
        Assert.False(SignInSchemeRegistration.IsThisInstalls(Others($"\"{Installed}\" \"%1\""), Installed));
        Assert.False(SignInSchemeRegistration.IsThisInstalls(null, Installed));
    }
}
