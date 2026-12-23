using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

internal sealed class Contract : ISignatureTypeProvider<string, object?>
{
    private readonly MetadataReader metadata;
    private Contract(MetadataReader reader) { metadata = reader; }

    // Read ECMA-335 metadata only. Never execute a game assembly or load it into the test process.
    internal static string[] Read(string path, bool portable = false)
    {
        using var stream = File.OpenRead(path);
        return Read(stream, portable);
    }

    internal static string[] Read(Stream stream, bool portable = false)
    {
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        var name = reader.GetString(reader.GetAssemblyDefinition().Name);
        if (name != (portable ? "MissionTests" : "DuskersAPI")) throw new InvalidDataException("Unexpected assembly " + name);
        return new Contract(reader).Entries().Order(StringComparer.Ordinal).ToArray();
    }

    private IEnumerable<string> Entries()
    {
        foreach (var handle in metadata.TypeDefinitions)
        {
            var definition = metadata.GetTypeDefinition(handle);
            if (!Visible(handle)) continue;
            var name = GetTypeFromDefinition(metadata, handle, 0);
            if (!name.StartsWith("DuskersAPI.", StringComparison.Ordinal)) continue;
            var flags = definition.Attributes & (TypeAttributes.Sealed | TypeAttributes.Abstract | TypeAttributes.Interface);
            yield return "type " + name + " : " + TypeName(definition.BaseType) + Flags(flags) + Constraints(definition.GetGenericParameters());
            foreach (var item in definition.GetInterfaceImplementations())
                yield return name + " implements " + TypeName(metadata.GetInterfaceImplementation(item).Interface);
            foreach (var fieldHandle in definition.GetFields())
            {
                var field = metadata.GetFieldDefinition(fieldHandle);
                if ((field.Attributes & FieldAttributes.FieldAccessMask) != FieldAttributes.Public) continue;
                var storage = field.Attributes & (FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.InitOnly);
                yield return name + "." + metadata.GetString(field.Name) + " : " + field.DecodeSignature(this, null) +
                    Flags(storage) + Constant(field.GetDefaultValue());
            }
            // Getters, setters and event accessors are separate entry points in the CLR.
            foreach (var methodHandle in definition.GetMethods())
            {
                var method = metadata.GetMethodDefinition(methodHandle);
                var access = method.Attributes & MethodAttributes.MemberAccessMask;
                if (access is not (MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem)) continue;
                var signature = method.DecodeSignature(this, null);
                var args = signature.ParameterTypes.ToArray();
                foreach (var parameterHandle in method.GetParameters())
                {
                    var parameter = metadata.GetParameter(parameterHandle);
                    if (parameter.SequenceNumber == 0) continue;
                    args[parameter.SequenceNumber - 1] += " " + metadata.GetString(parameter.Name) +
                        Flags(parameter.Attributes & (ParameterAttributes.Optional | ParameterAttributes.In | ParameterAttributes.Out)) +
                        Constant(parameter.GetDefaultValue());
                }
                var modifiers = method.Attributes & (MethodAttributes.Static | MethodAttributes.Abstract |
                    MethodAttributes.Virtual | MethodAttributes.Final);
                var arity = signature.GenericParameterCount == 0 ? "" : "`" + signature.GenericParameterCount;
                yield return name + "." + metadata.GetString(method.Name) + arity + "(" + string.Join(", ", args) + ") : " +
                    signature.ReturnType + Flags(modifiers) + (access == MethodAttributes.Public ? "" : " " + access) +
                    Constraints(method.GetGenericParameters());
            }
        }
    }

    private bool Visible(TypeDefinitionHandle handle)
    {
        var type = metadata.GetTypeDefinition(handle);
        var visibility = type.Attributes & TypeAttributes.VisibilityMask;
        return visibility == TypeAttributes.Public || visibility == TypeAttributes.NestedPublic && Visible(type.GetDeclaringType());
    }

    private static string Flags<T>(T flags) where T : struct, Enum =>
        flags.Equals(default(T)) ? "" : " [" + flags + "]";

    private string Constraints(GenericParameterHandleCollection handles)
    {
        var terms = new List<string>();
        foreach (var handle in handles)
        {
            var generic = metadata.GetGenericParameter(handle);
            if (generic.Attributes != 0) terms.Add(generic.Index + " " + generic.Attributes);
            foreach (var item in generic.GetConstraints())
                terms.Add(generic.Index + " " + TypeName(metadata.GetGenericParameterConstraint(item).Type));
        }
        return terms.Count == 0 ? "" : " where " + string.Join(", ", terms.Order(StringComparer.Ordinal));
    }

    private string Constant(ConstantHandle handle)
    {
        if (handle.IsNil) return "";
        var constant = metadata.GetConstant(handle);
        var bytes = metadata.GetBlobBytes(constant.Value);
        return " = " + (constant.TypeCode switch
        {
            ConstantTypeCode.NullReference => "null",
            ConstantTypeCode.String => System.Text.Json.JsonSerializer.Serialize(Encoding.Unicode.GetString(bytes)),
            ConstantTypeCode.Boolean => bytes[0] != 0 ? "true" : "false",
            _ => constant.TypeCode + " 0x" + Convert.ToHexString(bytes)
        });
    }

    private string TypeName(EntityHandle handle) => handle.IsNil ? "" : handle.Kind switch
    {
        HandleKind.TypeDefinition => GetTypeFromDefinition(metadata, (TypeDefinitionHandle)handle, 0),
        HandleKind.TypeReference => GetTypeFromReference(metadata, (TypeReferenceHandle)handle, 0),
        HandleKind.TypeSpecification => GetTypeFromSpecification(metadata, null, (TypeSpecificationHandle)handle, 0),
        _ => throw new InvalidDataException("Unexpected type " + handle.Kind)
    };

    private string Prefix(StringHandle space) => space.IsNil ? "" : metadata.GetString(space) + ".";
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte kind)
    {
        var type = reader.GetTypeDefinition(handle);
        return (type.IsNested ? TypeName(type.GetDeclaringType()) + "+" : Prefix(type.Namespace)) + reader.GetString(type.Name);
    }

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte kind)
    {
        var type = reader.GetTypeReference(handle);
        return (type.ResolutionScope.Kind == HandleKind.TypeReference ? TypeName(type.ResolutionScope) + "+" :
            Prefix(type.Namespace)) + reader.GetString(type.Name);
    }

    public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte kind)
        => reader.GetTypeSpecification(handle).DecodeSignature(this, context);
    public string GetPrimitiveType(PrimitiveTypeCode type) => type.ToString();
    public string GetGenericInstantiation(string type, ImmutableArray<string> parameters) => type + "<" + string.Join(", ", parameters) + ">";
    public string GetGenericTypeParameter(object? context, int index) => "!" + index;
    public string GetGenericMethodParameter(object? context, int index) => "!!" + index;
    public string GetByReferenceType(string type) => type + "&";
    public string GetPointerType(string type) => type + "*";
    public string GetPinnedType(string type) => type + " pinned";
    public string GetArrayType(string type, ArrayShape shape) => type + "[" + new string(',', shape.Rank - 1) + "]";
    public string GetSZArrayType(string type) => type + "[]";
    public string GetModifiedType(string modifier, string type, bool required) =>
        type + (required ? " modreq(" : " modopt(") + modifier + ")";
    public string GetFunctionPointerType(MethodSignature<string> signature) =>
        "function(" + string.Join(", ", signature.ParameterTypes) + ") -> " + signature.ReturnType;
}
