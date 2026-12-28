using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Measure.Scorer.Tests;

/// <summary>Writes a minimal .NET assembly that only declares the given top-level types, for tests that read assembly metadata.</summary>
internal static class TinyAssembly
{
    /// <summary>Public types; the assembly is named after the file.</summary>
    public static void Write(string path, params (string Namespace, string Name)[] types) =>
        WriteNamed(path, Path.GetFileNameWithoutExtension(path), types);

    /// <summary>As <see cref="Write"/>, with an assembly name other than the file name.</summary>
    public static void WriteNamed(string path, string name, params (string Namespace, string Name)[] types) =>
        WriteAssembly(path, name, null, [.. types.Select(type => (type.Namespace, type.Name, true))]);

    /// <summary>Public or internal types, and an optional [InternalsVisibleTo] for the assembly named <paramref name="internalsVisibleTo"/>.</summary>
    public static void WriteLibrary(string path, string? internalsVisibleTo, params (string Namespace, string Name, bool Public)[] types) =>
        WriteAssembly(path, Path.GetFileNameWithoutExtension(path), internalsVisibleTo, types);

    private static void WriteAssembly(string path, string name, string? internalsVisibleTo, (string Namespace, string Name, bool Public)[] types)
    {
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString(name + ".dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        var assembly = metadata.AddAssembly(metadata.GetOrAddString(name), new Version(1, 0, 0, 0), default, default, default, AssemblyHashAlgorithm.Sha1);
        var runtime = metadata.AddAssemblyReference(metadata.GetOrAddString("System.Runtime"), new Version(10, 0, 0, 0), default, default, default, default);
        var objectType = metadata.AddTypeReference(runtime, metadata.GetOrAddString("System"), metadata.GetOrAddString("Object"));
        if (internalsVisibleTo is not null)
        {
            var attributeType = metadata.AddTypeReference(
                runtime, metadata.GetOrAddString("System.Runtime.CompilerServices"), metadata.GetOrAddString("InternalsVisibleToAttribute"));
            var signature = new BlobBuilder();
            new BlobEncoder(signature).MethodSignature(isInstanceMethod: true).Parameters(1, returnType => returnType.Void(), parameters => parameters.AddParameter().Type().String());
            var constructor = metadata.AddMemberReference(attributeType, metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(signature));
            var value = new BlobBuilder();
            value.WriteUInt16(1); // prolog
            value.WriteSerializedString(internalsVisibleTo);
            value.WriteUInt16(0); // no named arguments
            metadata.AddCustomAttribute(assembly, constructor, metadata.GetOrAddBlob(value));
        }

        var noFields = MetadataTokens.FieldDefinitionHandle(1);
        var noMethods = MetadataTokens.MethodDefinitionHandle(1);
        metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, noFields, noMethods);
        foreach (var (ns, typeName, isPublic) in types)
        {
            metadata.AddTypeDefinition(
                (isPublic ? TypeAttributes.Public : TypeAttributes.NotPublic) | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed,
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
