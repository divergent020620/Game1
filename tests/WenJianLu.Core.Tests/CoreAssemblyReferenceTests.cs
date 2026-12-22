using Xunit;
using WenJianLu.Core;

namespace WenJianLu.Core.Tests;

public sealed class CoreAssemblyReferenceTests
{
    [Fact]
    public void CoreAssembly_DoesNotReferenceGodotAssemblies()
    {
        var godotReferences = typeof(CoreAssemblyInfo).Assembly
            .GetReferencedAssemblies()
            .Where(reference => reference.Name?.StartsWith("Godot", StringComparison.Ordinal) == true);

        Assert.Empty(godotReferences);
    }
}

