using System.Text.Json.Serialization;
using P2Pulse.Core.Serialization;

namespace P2Pulse.Core.Models;

/// <summary>
/// Сторона стакана в нотации P2P API: 0 — Buy, 1 — Sell.
/// </summary>
[JsonConverter(typeof(P2PSideJsonConverter))]
public enum P2PSide
{
    Buy = 0,
    Sell = 1,
}
