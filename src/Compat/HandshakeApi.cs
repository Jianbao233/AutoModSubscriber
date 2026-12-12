using System.Reflection;

namespace AutoModSubscriber.Compat;

/// <summary>Choose the wire format from the actual game types, independently of the Steam branch.</summary>
internal sealed class HandshakeApi
{
    internal enum Format { Initial, Nested, Dedicated }
    internal Format Mode { get; }
    internal MethodInfo HostMethod { get; }
    internal MethodInfo ClientMethod { get; }
    private readonly FieldInfo? _nestedVersion;
    private readonly FieldInfo? _remoteVersion;
    private readonly FieldInfo _otherMods;

    internal HandshakeApi(Type? initial, Type? peer, Type? manager)
    {
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var reader = manager?.GetMethod("TryReadHandshakeMessage", instance);
        if (reader != null && peer != null)
        {
            Mode = Format.Dedicated;
            HostMethod = RequireMethod(peer, "LocalDefault");
            ClientMethod = reader;
            _remoteVersion = RequireField(reader.ReturnType, "remoteVersionInfo");
            _otherMods = RequireField(peer, "otherMods");
            return;
        }

        if (initial == null) throw new MissingMemberException("No supported game handshake found");
        ClientMethod = RequireMethod(initial, "Deserialize");
        _nestedVersion = initial.GetField("versionInfo");
        // 0.110.1 also uses PeerVersionInfo in player records and join requests.
        // Limit both hooks to the host's initial message so unrelated traffic cannot replace the map.
        Mode = _nestedVersion == null ? Format.Initial : Format.Nested;
        HostMethod = RequireMethod(initial, Mode == Format.Initial ? "Basic" : "Serialize");
        _otherMods = RequireField(_nestedVersion?.FieldType ?? initial, "otherMods");
    }

    internal List<string>? HostMods(object message) => Mods(message);

    internal List<string>? RemoteMods(object message) =>
        Mods(_remoteVersion == null ? message : _remoteVersion.GetValue(message));

    private List<string>? Mods(object? message)
    {
        if (message == null) return null;
        var version = _nestedVersion == null ? message : _nestedVersion.GetValue(message);
        return version == null ? null : _otherMods.GetValue(version) as List<string>;
    }

    private static MethodInfo RequireMethod(Type type, string name) =>
        type.GetMethod(name) ?? throw new MissingMethodException(type.FullName, name);
    private static FieldInfo RequireField(Type type, string name) =>
        type.GetField(name) ?? throw new MissingFieldException(type.FullName, name);
}
