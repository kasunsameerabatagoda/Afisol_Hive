namespace HiveP.Application.DTOs;

public sealed record ConnectorActionResult(
    int ConnectorId,
    string Status,
    string Message,
    string Timestamp,
    long RowsSynced = 0);

public sealed record ConnectorSettings(bool AllowPrivateEndpoints = false);
