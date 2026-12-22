namespace Hashkeeper.Contracts;

/// <summary>Response of <c>GET /health</c>.</summary>
public sealed record HealthResponse(string Status);
