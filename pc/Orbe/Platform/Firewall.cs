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

    public static bool IsAllowed(int port)
    {
        try
        {
            return Allows(Create("HNetCfg.FwPolicy2").Rules, Environment.ProcessPath!, port);
        }
        catch (COMException)
        {
            return false;
        }
    }

    /// <summary>
    /// Hay permiso si este programa, en esta carpeta, tiene sus reglas de TCP y UDP para el puerto y ningún bloqueo.
    /// Se buscan por programa y no por nombre: otra copia de Orbe tiene reglas con el mismo nombre.
    /// </summary>
    public static bool Allows(dynamic rules, string path, int port)
    {
        bool tcp = false, udp = false;
        foreach (var rule in rules)
        {
            if (!IsFor(rule, path) || !rule.Enabled || rule.Direction != Inbound) continue;
            if (rule.Action == Block) return false; // Un bloqueo gana a cualquier permiso.
            if (rule.Action != Allow || (string)rule.LocalPorts != port.ToString()) continue;
            if (rule.Protocol == Tcp) tcp = true;
            else if (rule.Protocol == Udp) udp = true;
        }
        return tcp && udp;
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
            // Solo se tocan las reglas de esta copia: las de otra copia de Orbe se dejan como están.
            RemoveOwn(rules, path);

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
