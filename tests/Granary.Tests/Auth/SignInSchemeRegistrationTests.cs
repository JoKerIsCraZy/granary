using Granary.Core.Auth.External;

namespace Granary.Tests.Auth;

/// <summary>When Granary writes the registration of Silo's sign-in redirect, and when it leaves it alone.</summary>
public sealed class SignInSchemeRegistrationTests
{
    private const string Installed = @"C:\Users\someone\AppData\Local\Granary\current\Granary.exe";

    private static bool Exists(string path) => path.StartsWith(@"C:\Programs\", StringComparison.Ordinal);

    [Fact]
    public void NoRegistration_IsWritten()
    {
        Assert.Equal(SignInSchemeAction.Write, SignInSchemeRegistration.Decide(null, false, Installed, Exists));
        Assert.Equal(SignInSchemeAction.Write, SignInSchemeRegistration.Decide("  ", false, Installed, Exists));
    }

    [Fact]
    public void ThisGranarysRegistration_IsKept()
    {
        Assert.Equal(SignInSchemeAction.Keep, SignInSchemeRegistration.Decide($"\"{Installed}\" \"%1\"", true, Installed, Exists));
    }

    [Fact]
    public void ThisGranarysCommandWithoutTheMark_IsWrittenAgainWithIt()
    {
        Assert.Equal(SignInSchemeAction.Write, SignInSchemeRegistration.Decide($"\"{Installed}\" \"%1\"", false, Installed, Exists));
    }

    [Fact]
    public void ARegistrationGranaryMarked_ForAnotherInstall_IsTakenOver()
    {
        Assert.Equal(SignInSchemeAction.Write,
            SignInSchemeRegistration.Decide("\"C:\\Programs\\old\\Granary.exe\" \"%1\"", true, Installed, Exists));
    }

    [Fact]
    public void AnotherProgramNamedGranary_IsLeftAlone()
    {
        // The file name proves nothing; only Granary's mark does.
        Assert.Equal(SignInSchemeAction.LeaveTaken,
            SignInSchemeRegistration.Decide("\"C:\\Programs\\other\\Granary.exe\" \"%1\"", false, Installed, Exists));
    }

    [Fact]
    public void ARegistrationOfAProgramThatIsCertainlyGone_IsTakenOver()
    {
        Assert.Equal(SignInSchemeAction.Write, SignInSchemeRegistration.Decide("\"D:\\gone\\Other.exe\" \"%1\"", false, Installed, Exists));
        Assert.Equal(SignInSchemeAction.Write, SignInSchemeRegistration.Decide("D:\\gone\\Other.exe", false, Installed, Exists));
    }

    [Fact]
    public void AnotherProgramsRegistration_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken,
            SignInSchemeRegistration.Decide("\"C:\\Programs\\Other\\Other.exe\" \"%1\"", false, Installed, Exists));
    }

    [Fact]
    public void AnUnquotedPathWithSpaces_IsLeftAlone_SinceWindowsMayStartAProgramFurtherOn()
    {
        Assert.Null(SignInSchemeRegistration.ProgramOf("C:\\Program Files\\Other\\Other.exe \"%1\""));
        Assert.Equal(SignInSchemeAction.LeaveTaken,
            SignInSchemeRegistration.Decide("C:\\Program Files\\Other\\Other.exe \"%1\"", false, Installed, _ => false));
    }

    [Fact]
    public void Uninstalling_RemovesOnlyThisInstallsRegistration()
    {
        Assert.True(SignInSchemeRegistration.IsFor($"\"{Installed}\" \"%1\"", Installed));
        Assert.False(SignInSchemeRegistration.IsFor("\"C:\\Programs\\old\\Granary.exe\" \"%1\"", Installed));
        Assert.False(SignInSchemeRegistration.IsFor(null, Installed));
    }
}
