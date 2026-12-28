namespace HexIDE.Runtime.Serialization;

public interface IDeserializeErrorSink
{
    void LogError(string error);

    // Hosts without localization retain the English diagnostic; the IDE resolves the key instead.
    void LogError(string key, string fallback, params object[] arguments) =>
        LogError(string.Format(fallback, arguments));

    /// <summary>
    /// Told of something in the file that couldn't be read and is kept as it is, so nothing is lost and nothing has to stop for it
    /// (#8508). A host that has nobody to tell does nothing.
    /// </summary>
    void LogKept(string key, string fallback, params object[] arguments) { }
}