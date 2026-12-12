// Match the field and method shapes used by the three game protocols.
internal static class HandshakeFixtures
{
    public struct Initial
    {
        public List<string>? otherMods;
        public static Initial Basic() => new() { otherMods = [] };
        public void Deserialize() { }
    }

    public struct Peer
    {
        public List<string>? otherMods;
        public static Peer LocalDefault() => new() { otherMods = [] };
        public void Deserialize() { }
    }

    public struct Nested
    {
        public Peer versionInfo;
        public void Serialize() { }
        public void Deserialize() { }
    }

    public struct Result
    {
        public Peer? remoteVersionInfo;
    }

    public sealed class Manager
    {
        private Result TryReadHandshakeMessage() => default;
    }
}
