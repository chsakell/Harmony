using Harmony.Api.IntegrationTests.Harness;
using Shouldly;
using Xunit;

namespace Harmony.Api.IntegrationTests.Startup
{
    /// <summary>
    /// The Api starts when its current directory has no <c>Files</c> folder, as in a fresh clone or a container, and
    /// creates the folder it serves <c>/Files</c> from (#48). The test host starts the Api in an empty temporary folder,
    /// so the host starting at all reproduces the bug.
    /// </summary>
    public class FilesFolderTests(ApiTestHost host)
    {
        [Fact]
        [Trait("Bug", "48")]
        public async Task Startup_NoFilesFolder_StartsAndCreatesIt()
        {
            var api = await host.GetAsync();

            Directory.Exists(Path.Combine(api.Folder, "Files")).ShouldBeTrue();
        }
    }
}
