using Game.Server.Services;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Game.Tests;

public sealed class ClientNetLogStoreTests
{
    [Fact]
    public async Task SaveAsync_WritesJsonUnderLogsNetClient()
    {
        var root = Path.Combine(Path.GetTempPath(), "cradle-netlog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var env = new TestHostEnvironment(root);
            var store = new ClientNetLogStore(env, NullLogger<ClientNetLogStore>.Instance);
            var dump = new { enabled = false, world = Array.Empty<object>(), ping = Array.Empty<object>() };

            var saved = await store.SaveAsync(dump, "conn-abc123", "WeiWalker", "TestAgent", "High");

            Assert.True(File.Exists(saved.FullPath));
            Assert.StartsWith(ClientNetLogStore.RelativeDirectory + "/", saved.RelativePath);
            Assert.Equal($"/api/admin/net-logs/{saved.FileName}", saved.FetchUrl);

            var list = store.ListRecent();
            Assert.Contains(list, i => i.FileName == saved.FileName);

            var (ok, _, json, _) = await store.TryReadAsync(saved.FileName);
            Assert.True(ok);
            Assert.Contains("WeiWalker", json);
            Assert.Contains("High", json);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* ignore */ }
        }
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public TestHostEnvironment(string contentRootPath)
        {
            ContentRootPath = contentRootPath;
            ContentRootFileProvider = new PhysicalFileProvider(contentRootPath);
        }

        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Game.Tests";
        public string ContentRootPath { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; }
    }
}
