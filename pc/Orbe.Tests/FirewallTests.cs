using System.Collections;
using Orbe.Platform;
using Xunit;

namespace Orbe.Tests;

public class FirewallTests
{
    private const string Mine = @"C:\Orbe\salida\Orbe.exe", Other = @"C:\Orbe\bin\Orbe.exe";

    public sealed class Rule
    {
        public string Name { get; set; } = "Orbe";
        public string? ApplicationName { get; set; }
        public int Action { get; set; }
        public int Direction { get; set; } = 1;
        public bool Enabled { get; set; } = true;
    }

    /// <summary>Como Windows: borra por nombre, y si hay varias iguales quita solo la primera.</summary>
    public sealed class Rules(params Rule[] rules) : IEnumerable
    {
        public List<Rule> All { get; } = [.. rules];
        public void Remove(string name) => All.Remove(All.First(r => r.Name == name));
        public IEnumerator GetEnumerator() => All.ToArray().GetEnumerator();
    }

    private static Rules Repeated() => new(
        new Rule { ApplicationName = Other, Action = 1 }, new Rule { ApplicationName = Other, Action = 1 },
        new Rule { ApplicationName = Mine.ToLowerInvariant() }, new Rule { ApplicationName = Mine.ToLowerInvariant() },
        new Rule { ApplicationName = null });

    [Fact]
    public void Quita_solo_los_bloqueos_de_este_programa_aunque_los_nombres_se_repitan()
    {
        var rules = Repeated();
        Assert.True(Firewall.HasBlock(rules, Mine));

        Firewall.RemoveOwn(rules, Mine);

        Assert.False(Firewall.HasBlock(rules, Mine));
        Assert.Equal([Other, Other, null], rules.All.Select(r => r.ApplicationName));
        Assert.All(rules.All, r => Assert.Equal("Orbe", r.Name));
    }

    [Fact]
    public void Un_bloqueo_de_otra_copia_o_apagado_no_cuenta()
    {
        var rules = new Rules(new Rule { ApplicationName = Other }, new Rule { ApplicationName = Mine, Enabled = false }, new Rule { ApplicationName = Mine, Action = 1 });
        Assert.False(Firewall.HasBlock(rules, Mine));
    }
}
