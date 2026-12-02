using System.Reflection;
using System.Text.RegularExpressions;

namespace SWLOR.Toolset.Domain.GameData.GameCode
{
    /// <summary>
    /// Resolves <c>const string Name = Holder.Value;</c> in a source scan. Content definitions name some ids as constants held
    /// by a static class in a lower domain (for example <c>CapstoneQuestIds</c>), so the same-file pattern alone never sees
    /// their value. The value is read from the compiled game assembly the toolset already references, so a holder that moves
    /// to another folder or file still resolves and no list of holder names needs keeping.
    /// </summary>
    internal static class QualifiedConstantResolver
    {
        private static readonly Regex QualifiedConstRegex = new(
            @"const\s+string\s+(?<name>[A-Za-z_]\w*)\s*=\s*(?<holder>[A-Za-z_]\w*)\.(?<member>[A-Za-z_]\w*)\s*;",
            RegexOptions.Compiled);

        private static readonly Lazy<ILookup<string, Type>> StaticHolders = new(() =>
            typeof(SWLOR.Game.Server.Domain.Foundation.ISnippetListDefinition).Assembly
                .GetTypes()
                .Where(type => type.IsAbstract && type.IsSealed && type.IsPublic)
                .ToLookup(type => type.Name, StringComparer.Ordinal));

        /// <summary>Adds every <c>const string Name = Holder.Value;</c> in the text whose holder constant exists.</summary>
        public static void AddTo(string text, IDictionary<string, string> constants)
        {
            foreach (Match match in QualifiedConstRegex.Matches(text))
            {
                var value = Read(match.Groups["holder"].Value, match.Groups["member"].Value);
                if (value != null)
                    constants[match.Groups["name"].Value] = value;
            }
        }

        private static string? Read(string holder, string member)
        {
            foreach (var type in StaticHolders.Value[holder])
            {
                var field = type.GetField(member, BindingFlags.Public | BindingFlags.Static);
                if (field is { IsLiteral: true } && field.FieldType == typeof(string))
                    return (string?)field.GetRawConstantValue();
            }

            return null;
        }
    }
}
