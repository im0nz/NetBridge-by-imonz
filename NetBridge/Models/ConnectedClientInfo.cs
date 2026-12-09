namespace NetBridge.Models;

public sealed class ConnectedClientInfo
{
    public string IpAddress { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public string HostName { get; set; } = "Connected Device";
    public string ConnectionType { get; set; } = "Wi-Fi";
}
