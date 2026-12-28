using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Measure.Scorer.Tests;

/// <summary>Writes a minimal .NET assembly that only declares the given top-level types, for tests that read assembly metadata.</summary>
internal static class TinyAssembly
{
    public static void Write(string path, params (string Namespace, string Name)[] types) =>
        WriteNamed(path, Path.GetFileNameWithoutExtension(path), types);

    /// <summary>As <see cref="Write"/>, with an assembly name other than the file name.</summary>
    public static void WriteNamed(string path, string name, params (string Namespace, string Name)[] types)
    {
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString(name + ".dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        metadata.AddAssembly(metadata.GetOrAddString(name), new Version(1, 0, 0, 0), default, default, default, AssemblyHashAlgorithm.Sha1);
        var runtime = metadata.AddAssemblyReference(metadata.GetOrAddString("System.Runtime"), new Version(10, 0, 0, 0), default, default, default, default);
        var objectType = metadata.AddTypeReference(runtime, metadata.GetOrAddString("System"), metadata.GetOrAddString("Object"));
        var noFields = MetadataTokens.FieldDefinitionHandle(1);
        var noMethods = MetadataTokens.MethodDefinitionHandle(1);
        metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, noFields, noMethods);
        foreach (var (ns, typeName) in types)
        {
            metadata.AddTypeDefinition(
                TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed,
                metadata.GetOrAddString(ns),
                metadata.GetOrAddString(typeName),
                objectType,
                noFields,
                noMethods);
        }

        var image = new BlobBuilder();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), new BlobBuilder()).Serialize(image);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        image.WriteContentTo(file);
    }
}
