using Prism.Mvvm;
using ProxyManager.Core.Security;

namespace ProxyManager.Core.Models;

public class ProxyServer : BindableBase
{
    private string _name = "";
    private bool _isEnabled = true;
    private ProxyProtocol _protocol;
    private string _host = "";
    private int _port;
    private string? _username;
    private string? _encryptedPassword;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public ProxyProtocol Protocol
    {
        get => _protocol;
        set => SetProperty(ref _protocol, value);
    }

    public string Host
    {
        get => _host;
        set => SetProperty(ref _host, value);
    }

    public int Port
    {
        get => _port;
        set => SetProperty(ref _port, value);
    }

    public string? Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    public string? EncryptedPassword
    {
        get => _encryptedPassword;
        set => SetProperty(ref _encryptedPassword, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public static ProxyServer Parse(string input, ProxyProtocol protocol)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);

        var parts = input.Split(':', 4);
        if (parts.Length < 2 || !int.TryParse(parts[1], out var port))
        {
            throw new FormatException("代理格式必须为 IP:端口[:账号[:密码]]。");
        }

        return new ProxyServer
        {
            Name = parts[0],
            Host = parts[0],
            Port = port,
            Username = parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null,
            EncryptedPassword = parts.Length > 3 ? DpapiHelper.Encrypt(parts[3]) : null,
            Protocol = protocol
        };
    }
}
