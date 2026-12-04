using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Domain.Foundation;

/// <summary>
/// The reads and writes of saved GFF fields the saved character and its items use: scalars, locals, parts and
/// text, with no migration rule. The migrations that apply rules to saved data are <c>StoredObjectMigrations</c>.
/// </summary>
internal sealed partial class StoredObjectData
{
    internal static int ReadScalar(Field field) => BinaryPrimitives.ReadInt32LittleEndian(field.Data);
    internal static string ReadVariableName(Node variable)
    {
        var name = variable.Fields.SingleOrDefault(x => x.Name == "Name" && x.Type == 10);
        return name == null ? null : Encoding.UTF8.GetString(name.Data.AsSpan(4));
    }

    // GFF labels hold 16 characters, so long extended part names are saved truncated.
    private static string ExtendedLabel(string label) => ("x" + label).Length > 16 ? ("x" + label).Substring(0, 16) : "x" + label;

    /// <summary>The extended part field wins over the byte-sized one, as when the engine loads an item.</summary>
    internal static int ReadPart(Node item, string label)
    {
        var extended = item.Fields.SingleOrDefault(x => x.Name == ExtendedLabel(label));
        if (extended != null) return ReadScalar(extended);
        var part = item.Fields.SingleOrDefault(x => x.Name == label);
        return part == null ? 0 : ReadScalar(part);
    }

    /// <summary>
    /// Saves both the byte-sized and the extended part fields, as the engine does: a part above 255 leaves
    /// the byte-sized field at 0 and lives only in the extended one.
    /// </summary>
    internal static void WritePart(Node item, string label, int value)
    {
        void Set(uint type, string name, int data)
        {
            var field = MakeField(type, name, BitConverter.GetBytes(data));
            var index = item.Fields.FindIndex(x => x.Name == name);
            if (index >= 0) item.Fields[index] = field;
            else item.Fields.Add(field);
        }
        Set(0, label, value <= byte.MaxValue ? value : 0);
        Set(2, ExtendedLabel(label), value);
    }

    internal static string ReadResRef(Node item)
    {
        var field = item.Fields.SingleOrDefault(x => x.Name == "TemplateResRef" && x.Type == 11);
        return field == null ? null : Encoding.ASCII.GetString(field.Data, 1, field.Data[0]);
    }

    internal static BaseItem ReadBaseItem(Node item) => (BaseItem)ReadInteger(item, "BaseItem");

    internal static int ReadInteger(Node node, string name)
    {
        var field = node.Fields.FirstOrDefault(x => x.Name == name && x.Type <= 5);
        return field == null ? 0 : field.Type switch
        {
            1 => (sbyte)field.Data[0],
            3 => BinaryPrimitives.ReadInt16LittleEndian(field.Data),
            _ => ReadScalar(field),
        };
    }

    internal static void WriteInteger(Node node, string name, int value)
    {
        var field = node.Fields.First(x => x.Name == name);
        field.Data = BitConverter.GetBytes(value);
    }

    /// <summary>GetItemAppearance(SimpleModel, 0).</summary>
    internal static int ReadSimpleModel(Node item) => ReadPart(item, "ModelPart1");

    internal static void WriteSimpleModel(Node item, int model) => WritePart(item, "ModelPart1", model);

    /// <summary>The first local with this name and NWN variable type (1 integer, 3 string), as GetLocal* reads it.</summary>
    internal static Node FindLocal(Node item, string name, int variableType)
    {
        var variables = item.Fields.SingleOrDefault(x => x.Name == "VarTable" && x.Type == 15);
        return variables?.Children.FirstOrDefault(variable =>
            ReadVariableName(variable) == name && ReadInteger(variable, "Type") == variableType);
    }

    internal static int ReadLocalInteger(Node item, string name)
    {
        var variable = FindLocal(item, name, 1);
        var value = variable?.Fields.SingleOrDefault(x => x.Name == "Value" && x.Type == 5);
        return value == null ? 0 : ReadScalar(value);
    }

    internal static void WriteLocalInteger(Node item, string name, int value)
    {
        var variable = FindLocal(item, name, 1);
        if (variable != null)
        {
            variable.Fields.Single(x => x.Name == "Value" && x.Type == 5).Data = BitConverter.GetBytes(value);
            return;
        }
        var variables = item.Fields.SingleOrDefault(x => x.Name == "VarTable" && x.Type == 15);
        if (variables == null)
        {
            variables = MakeField(15, "VarTable", children: new List<Node>());
            item.Fields.Add(variables);
        }
        variables.Children.Add(new Node
        {
            Fields = new List<Field>
            {
                MakeField(10, "Name", StringData(name)),
                MakeField(4, "Type", BitConverter.GetBytes(1)),
                MakeField(5, "Value", BitConverter.GetBytes(value)),
            }
        });
    }

    internal static string ReadText(Node variable)
    {
        var value = variable.Fields.Single(x => x.Name == "Value" && x.Type == 10);
        return Encoding.UTF8.GetString(value.Data.AsSpan(4));
    }

    internal static void WriteText(Node variable, string text)
        => variable.Fields.Single(x => x.Name == "Value" && x.Type == 10).Data = StringData(text);

    /// <summary>The engine saves item properties with their index as the struct type (locals all use 0).</summary>
    internal static void NumberListElements(Field list)
    {
        for (var index = 0; index < list.Children.Count; index++)
            list.Children[index].Type = (uint)index;
    }

    internal static byte[] StringData(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return BitConverter.GetBytes(bytes.Length).Concat(bytes).ToArray();
    }
}
