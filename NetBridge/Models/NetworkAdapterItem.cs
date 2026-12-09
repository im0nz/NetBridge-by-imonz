namespace NetBridge.Models;

public sealed class NetworkAdapterItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public bool IsWireless { get; set; }
    public bool IsUp { get; set; }

    public override string ToString() => $"{Name} ({Description})";
}
