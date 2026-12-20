using System.Runtime.CompilerServices;

namespace VK.Tools.SourceGenerators.UnitTests;

public static class TestInitializer
{
    [ModuleInitializer]
    public static void Initialize()
    {
        VerifySourceGenerators.Initialize();
    }
}




