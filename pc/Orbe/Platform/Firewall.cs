using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Orbe.Platform;

/// <summary>Permiso del firewall: solo este programa, solo su puerto y solo desde la red local.</summary>
public static class Firewall
{
    public const string InstallArgument = "--install-firewall";
    private const int Tcp = 6, Udp = 17, Inbound = 1, Block = 0, Allow = 1, AllProfiles = 0x7FFFFFFF;

    private static string RuleName(int protocol) => protocol == Tcp ? "Orbe (TCP)" : "Orbe (UDP)";
    private static dynamic Create(string progId) => Activator.CreateInstance(Type.GetTypeFromProgID(progId, throwOnError: true)!)!;

    public static bool IsAllowed(int port) => Matches(Tcp, port) && Matches(Udp, port) && !IsBlocked();

    private static bool IsBlocked()
    {
        try
        {
            return HasBlock(Create("HNetCfg.FwPolicy2").Rules, Environment.ProcessPath!);
        }
        catch (COMException)
        {
            return false;
        }
    }

    /// <summary>Un bloqueo de Windows para este programa gana a cualquier permiso.</summary>
    public static bool HasBlock(dynamic rules, string path)
    {
        foreach (var rule in rules)
            if (IsFor(rule, path) && rule.Enabled && rule.Action == Block && rule.Direction == Inbound) return true;
        return false;
    }

    /// <summary>
    /// Quita las reglas de este programa. Windows solo borra por nombre y los nombres se repiten (otra copia de Orbe
    /// en otra carpeta), así que antes se le pone a cada una un nombre único.
    /// </summary>
    public static void RemoveOwn(dynamic rules, string path)
    {
        var own = new List<dynamic>();
        foreach (var rule in rules)
            if (IsFor(rule, path)) own.Add(rule);
        foreach (var rule in own)
        {
            var name = $"Orbe {Guid.NewGuid():N}";
            rule.Name = name;
            rules.Remove(name);
        }
    }

    private static bool IsFor(dynamic rule, string path) =>
        string.Equals((string?)rule.ApplicationName, path, StringComparison.OrdinalIgnoreCase);

    private static bool Matches(int protocol, int port)
    {
        try
        {
            var rule = Create("HNetCfg.FwPolicy2").Rules.Item(RuleName(protocol));
            return rule.Enabled && rule.Action == Allow && rule.Protocol == protocol && (string)rule.LocalPorts == port.ToString()
                && string.Equals((string)rule.ApplicationName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is COMException or FileNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Abre el aviso de administrador de Windows. Devuelve false si la persona lo rechaza.</summary>
    public static async Task<bool> RequestAsync(int port)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{InstallArgument} {port}")
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
            });
            if (process is null) return false;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Corre ya como administrador.</summary>
    public static int Install(int port)
    {
        try
        {
            var path = Environment.ProcessPath!;
            var rules = Create("HNetCfg.FwPolicy2").Rules;

            // Si antes se pulsó "Cancelar" en el aviso de Windows, quedó una regla que bloquea a Orbe y gana a las demás.
            RemoveOwn(rules, path);
            foreach (var name in new[] { RuleName(Tcp), RuleName(Udp) }) // De una copia de Orbe que estaba en otra carpeta.
                try { rules.Remove(name); } catch (Exception e) when (e is COMException or FileNotFoundException) { }

            foreach (var protocol in new[] { Tcp, Udp })
            {
                var rule = Create("HNetCfg.FWRule");
                rule.Name = RuleName(protocol);
                rule.Description = "Permite que tu teléfono controle este PC desde la red local.";
                rule.ApplicationName = path;
                rule.Protocol = protocol;
                rule.LocalPorts = port.ToString();
                rule.RemoteAddresses = "LocalSubnet";
                rule.Direction = Inbound;
                rule.Action = Allow;
                rule.Profiles = AllProfiles;
                rule.Enabled = true;
                rules.Add(rule);
            }
            return 0;
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException)
        {
            return 1;
        }
    }
}
