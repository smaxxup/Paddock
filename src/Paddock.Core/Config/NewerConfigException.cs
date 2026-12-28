namespace Paddock.Core.Config;

/// <summary>The file was written by a newer Paddock. It is intact, so nobody may repair, replace or overwrite it.</summary>
public sealed class NewerConfigException(string schemaVersion) : Exception(
    L.T($"config.json stammt von einer neueren Paddock-Version (Schema {schemaVersion}).",
        $"config.json comes from a newer Paddock version (schema {schemaVersion})."))
{
    public string SchemaVersion { get; } = schemaVersion;
}
