using System.Text.Json.Nodes;

namespace Orbe.Media;

/// <summary>Por dónde va lo que suena. Entre aviso y aviso, el teléfono sigue contando solo.</summary>
/// <param name="Id">Cambia con cada video: así un salto que llega tarde no cae en el siguiente.</param>
/// <param name="CanSeek">Se puede saltar a otro punto. Si no, la barra solo informa.</param>
public sealed record MediaTime(int Id, TimeSpan Position, TimeSpan Duration, bool Playing, double Rate, bool CanSeek)
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(1);

    /// <summary>El mismo video un rato después.</summary>
    public MediaTime After(TimeSpan elapsed) => Playing ? this with { Position = Clamp(Position + elapsed * Rate) } : this;

    public TimeSpan Clamp(TimeSpan position) => position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position;

    /// <summary>Si con lo que ya se avisó basta: el teléfono calcula <paramref name="now"/> sin ayuda.</summary>
    public static bool Expected(MediaTime? sent, TimeSpan elapsed, MediaTime? now)
    {
        if (sent is null || now is null) return sent == now;
        return sent with { Position = now.Position } == now && (sent.After(elapsed).Position - now.Position).Duration() < Tolerance;
    }

    /// <summary>Null se manda como duración 0: no hay barra que enseñar.</summary>
    public static JsonObject ToJson(MediaTime? time) => new()
    {
        ["t"] = "time", ["n"] = time?.Id ?? 0, ["pos"] = (int)(time?.Position.TotalMilliseconds ?? 0), ["dur"] = (int)(time?.Duration.TotalMilliseconds ?? 0),
        ["playing"] = time?.Playing ?? false, ["rate"] = time?.Rate ?? 1, ["seek"] = time?.CanSeek ?? false
    };
}

/// <summary>
/// Un salto recién pedido. Los programas tardan en contarle a Windows su posición nueva: mientras, se da por buena la pedida
/// para que la barra no vuelva atrás un momento.
/// </summary>
public sealed record MediaJump(int Id, TimeSpan To)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(3), Near = TimeSpan.FromSeconds(2);

    public MediaTime? Correct(MediaTime? real, TimeSpan elapsed)
    {
        if (real is null || real.Id != Id || elapsed > Wait) return real;
        var wanted = (real with { Position = real.Clamp(To) }).After(elapsed);
        return (wanted.Position - real.Position).Duration() < Near ? real : wanted;
    }
}
