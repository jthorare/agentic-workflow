using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>Builds a Computer the way a person typed it.</summary>
public sealed class ComputerBuilder
{
    private string _id = "laptop";
    private string _name = "Laptop";
    private string _host = "laptop.local";
    private string _user = "joi";
    private int _port = 22;

    /// <summary>Sets the computer id text.</summary>
    /// <param name="id">The id.</param>
    /// <returns>This builder.</returns>
    public ComputerBuilder WithId(string id)
    {
        _id = id;
        return this;
    }

    /// <summary>Sets the host.</summary>
    /// <param name="host">The host.</param>
    /// <returns>This builder.</returns>
    public ComputerBuilder WithHost(string host)
    {
        _host = host;
        return this;
    }

    /// <summary>Sets the user.</summary>
    /// <param name="user">The user.</param>
    /// <returns>This builder.</returns>
    public ComputerBuilder WithUser(string user)
    {
        _user = user;
        return this;
    }

    /// <summary>Sets the port.</summary>
    /// <param name="port">The port.</param>
    /// <returns>This builder.</returns>
    public ComputerBuilder WithPort(int port)
    {
        _port = port;
        return this;
    }

    /// <summary>Sets the display name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>This builder.</returns>
    public ComputerBuilder WithName(string name)
    {
        _name = name;
        return this;
    }

    /// <summary>Builds the computer.</summary>
    /// <returns>The computer.</returns>
    public Computer Build() => new(ComputerId.Create(_id).Value, _name, _host, _user, _port);
}
