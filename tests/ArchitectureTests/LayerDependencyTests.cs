using FluentAssertions;
using Xunit;

namespace ArchitectureTests;

public sealed class LayerDependencyTests
{
    [Fact]
    public void Domain_has_no_dependencies_on_outer_layers()
    {
        var references = typeof(MedSync.Domain.Entity).Assembly.GetReferencedAssemblies().Select(x => x.Name).ToArray();
        references.Should().NotContain(["MedSync.Application", "MedSync.Infrastructure", "MedSync.Api"]);
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_api()
    {
        var references = typeof(MedSync.Application.IAuthService).Assembly.GetReferencedAssemblies().Select(x => x.Name).ToArray();
        references.Should().NotContain(["MedSync.Infrastructure", "MedSync.Api"]);
    }
}
