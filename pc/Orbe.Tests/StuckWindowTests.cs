using System.Net;
using Orbe.Net;
using Orbe.Security;

namespace Orbe.Tests;

public sealed class StuckWindowTests
{
    /// <summary>Un hilo de ventana atascado: acepta trabajo y nunca lo hace.</summary>
    private sealed class StuckContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
        public override void Send(SendOrPostCallback d, object? state) { }
    }

    [Fact]
    public async Task El_telefono_entra_aunque_la_ventana_este_atascada()
    {
        var dir = Directory.CreateTempSubdirectory("orbe-test").FullName;
        var previous = SynchronizationContext.Current;
        OrbeServer server;
        SynchronizationContext.SetSynchronizationContext(new StuckContext()); // El servidor se arranca desde la ventana.
        try
        {
            server = Servers.Listen(() => new OrbeServer(new AppConfig(dir), Identity.LoadOrCreate(dir), new RecordingInput(), new FakeDisplays(), 0, IPAddress.Loopback));
            server.Start();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        try
        {
            using var phone = new TestPhone(new Uri(server.PairingUri()));
            var hello = await phone.PairAsync().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("hello", (string?)hello!["t"]);
        }
        finally
        {
            server.Dispose();
            Directory.Delete(dir, true);
        }
    }
}
