using System.Collections;
using Orbe.Platform;
using Xunit;

namespace Orbe.Tests;

public class FirewallTests
{
    private const string Mine = @"C:\Orbe\salida\Orbe.exe", Other = @"C:\Orbe\bin\Orbe.exe";
    private const int Tcp = 6, Udp = 17, Block = 0, Allow = 1, Port = 48620;

    public sealed class Rule : IFirewallRule
    {
        public string? Name { get; set; } = "Orbe";
        public string? Description { get; set; }
        public string? RemoteAddresses { get; set; }
        public int Profiles { get; set; }
        public string? ApplicationName { get; set; }
        public int Action { get; set; } = Allow;
        public int Direction { get; set; } = 1;
        public bool Enabled { get; set; } = true;
        public int Protocol { get; set; } = Tcp;
        public string? LocalPorts { get; set; } = "*";
    }

    /// <summary>Como Windows: borra por nombre, y si hay varias iguales quita solo la primera.</summary>
    public sealed class Rules(params Rule[] rules) : IFirewallRules
    {
        public List<Rule> All { get; } = [.. rules];
        public void Add(IFirewallRule rule) => All.Add((Rule)rule);
        public void Remove(string name) => All.Remove(All.First(r => r.Name == name));
        public IEnumerator GetEnumerator() => All.ToArray().GetEnumerator();
    }

    private static Rule Ours(string path, int protocol, int port = Port) =>
        new() { Name = protocol == Tcp ? "Orbe (TCP)" : "Orbe (UDP)", ApplicationName = path, Protocol = protocol, LocalPorts = port.ToString() };

    [Fact]
    public void Quita_solo_las_reglas_de_este_programa_aunque_los_nombres_se_repitan()
    {
        var rules = new Rules(
            new Rule { ApplicationName = Other }, new Rule { ApplicationName = Other, Protocol = Udp },
            new Rule { ApplicationName = Mine.ToLowerInvariant(), Action = Block }, new Rule { ApplicationName = Mine.ToLowerInvariant(), Action = Block, Protocol = Udp },
            Ours(Other, Tcp), Ours(Other, Udp), new Rule { ApplicationName = null });

        Firewall.RemoveOwn(rules, Mine);

        Assert.Equal([Other, Other, Other, Other, null], rules.All.Select(r => r.ApplicationName));
        Assert.Equal(["Orbe", "Orbe", "Orbe (TCP)", "Orbe (UDP)", "Orbe"], rules.All.Select(r => r.Name));
    }

    [Fact]
    public void Hay_permiso_con_las_dos_reglas_propias_del_puerto()
    {
        Assert.True(Firewall.Allows(new Rules(Ours(Mine, Tcp), Ours(Mine, Udp)), Mine, Port));
    }

    [Fact]
    public void Las_reglas_de_otra_copia_no_sirven_aunque_se_llamen_igual()
    {
        Assert.False(Firewall.Allows(new Rules(Ours(Other, Tcp), Ours(Other, Udp)), Mine, Port));
    }

    [Fact]
    public void Falta_permiso_si_falta_una_regla_o_es_de_otro_puerto()
    {
        Assert.False(Firewall.Allows(new Rules(Ours(Mine, Tcp)), Mine, Port));
        Assert.False(Firewall.Allows(new Rules(Ours(Mine, Tcp), Ours(Mine, Udp, 1234)), Mine, Port));
        Assert.False(Firewall.Allows(new Rules(Ours(Mine, Tcp), new Rule { ApplicationName = Mine, Protocol = Udp }), Mine, Port));
    }

    [Fact]
    public void Un_bloqueo_propio_quita_el_permiso_pero_uno_apagado_o_ajeno_no()
    {
        Assert.False(Firewall.Allows(new Rules(Ours(Mine, Tcp), Ours(Mine, Udp), new Rule { ApplicationName = Mine, Action = Block }), Mine, Port));
        Assert.True(Firewall.Allows(new Rules(Ours(Mine, Tcp), Ours(Mine, Udp), new Rule { ApplicationName = Mine, Action = Block, Enabled = false },
            new Rule { ApplicationName = Other, Action = Block }), Mine, Port));
    }
}
