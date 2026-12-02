using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace DoggoDex.Web.Tests.Testing;

/// <summary>
/// The smallest <see cref="IHostEnvironment"/> there is: a name, so the Development-only rules can be pinned
/// without starting a host.
/// </summary>
internal sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = environmentName;

    public string ApplicationName { get; set; } = "DoggoDex.Web";

    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
