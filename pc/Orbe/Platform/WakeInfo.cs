using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace Orbe.Platform;

/// <summary>Lo que el teléfono necesita para encender este PC más tarde: la dirección física de la tarjeta de red y su "difusión".</summary>
public static class WakeInfo
{
    /// <param name="local">Dirección por la que habla el teléfono; si es la del propio PC (pruebas), se elige la tarjeta con salida a internet.</param>
    public static JsonObject? For(IPAddress local)
    {
        try
        {
            if (local.IsIPv4MappedToIPv6) local = local.MapToIPv4();
            var cards = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(n => (Card: n, Props: n.GetIPProperties()))
                .ToList();
            var chosen = cards.FirstOrDefault(c => c.Props.UnicastAddresses.Any(a => a.Address.Equals(local)));
            if (chosen.Card is null)
                chosen = cards.FirstOrDefault(c => c.Props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork));
            if (chosen.Card is null) return null;

            var mac = chosen.Card.GetPhysicalAddress().GetAddressBytes();
            if (mac.Length != 6) return null;
            var v4 = chosen.Props.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
            var info = new JsonObject { ["mac"] = Convert.ToHexString(mac).ToLowerInvariant() };
            if (v4 is not null) info["bcast"] = Broadcast(v4.Address, v4.IPv4Mask).ToString();
            return info;
        }
        catch (Exception e)
        {
            Log.Error("No se pudo leer la tarjeta de red", e);
            return null;
        }
    }

    public static IPAddress Broadcast(IPAddress address, IPAddress mask)
    {
        var a = address.GetAddressBytes();
        var m = mask.GetAddressBytes();
        return new IPAddress([.. a.Select((b, i) => (byte)(b | ~m[i]))]);
    }
}
