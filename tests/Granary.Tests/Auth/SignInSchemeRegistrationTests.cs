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
        Assert.Equal(SignInSchemeAction.Write, SignInSchemeRegistration.Decide(null, Installed, Exists));
        Assert.Equal(SignInSchemeAction.Write, SignInSchemeRegistration.Decide("  ", Installed, Exists));
    }

    [Fact]
    public void ThisGranarysRegistration_IsKept()
    {
        Assert.Equal(SignInSchemeAction.Keep, SignInSchemeRegistration.Decide($"\"{Installed}\" \"%1\"", Installed, Exists));
    }

    [Fact]
    public void AnotherGranarysRegistration_IsTakenOver()
    {
        Assert.Equal(SignInSchemeAction.Write,
            SignInSchemeRegistration.Decide("\"C:\\Programs\\old\\Granary.exe\" \"%1\"", Installed, Exists));
    }

    [Fact]
    public void ARegistrationOfAProgramThatIsGone_IsTakenOver()
    {
        Assert.Equal(SignInSchemeAction.Write, SignInSchemeRegistration.Decide("\"D:\\gone\\Other.exe\" \"%1\"", Installed, Exists));
    }

    [Fact]
    public void AnotherProgramsRegistration_IsLeftAlone()
    {
        Assert.Equal(SignInSchemeAction.LeaveTaken,
            SignInSchemeRegistration.Decide("\"C:\\Programs\\Other\\Other.exe\" \"%1\"", Installed, Exists));
        Assert.Equal(SignInSchemeAction.LeaveTaken, SignInSchemeRegistration.Decide("C:\\Programs\\Other.exe %1", Installed, Exists));
    }

    [Fact]
    public void Uninstalling_RemovesOnlyThisInstallsRegistration()
    {
        Assert.True(SignInSchemeRegistration.IsFor($"\"{Installed}\" \"%1\"", Installed));
        Assert.False(SignInSchemeRegistration.IsFor("\"C:\\Programs\\old\\Granary.exe\" \"%1\"", Installed));
        Assert.False(SignInSchemeRegistration.IsFor(null, Installed));
    }
}
