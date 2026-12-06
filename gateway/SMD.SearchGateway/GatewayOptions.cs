namespace SMD.SearchGateway;

public sealed class GatewayOptions
{
    public int DebounceMilliseconds { get; set; } = 500;
    public int DuplicateWindowSeconds { get; set; } = 5;
    public int MaximumSmdWaitMilliseconds { get; set; } = 15000;
    public int MinimumSearchLength { get; set; } = 2;
    public int MaximumSearchLength { get; set; } = 100;
    public int ClientHttpPort { get; set; } = 8096;
    public int BackendHttpPort { get; set; } = 8097;
}
