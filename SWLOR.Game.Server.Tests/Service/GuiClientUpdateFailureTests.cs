using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A client update mutes its own property while the setter runs, so the value is not echoed back. A setter that threw
/// used to leave the property muted, and later server changes never reached the client.
/// </summary>
[TestFixture]
public class GuiClientUpdateFailureTests
{
    private Type _harness = null!;

    [OneTimeSetUp]
    public void CompileViewModelBase()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server")))
            root = root.Parent;
        root.Should().NotBeNull();

        // Run the actual view model base with a recording NUI boundary, rather than assert its text. The boundary is
        // imported inside the namespace, so it wins over NWScript and every other engine call still compiles.
        var source = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root!.FullName,
            "SWLOR.Game.Server", "Service", "GuiService", "GuiViewModelBase.cs"))).GetCompilationUnitRoot();
        var viewModelNamespace = source.Members.OfType<NamespaceDeclarationSyntax>().Single();
        source = source.ReplaceNode(viewModelNamespace, viewModelNamespace.AddUsings(
            SyntaxFactory.UsingDirective(SyntaxFactory.ParseName("NuiBoundary"))
                .WithStaticKeyword(SyntaxFactory.Token(SyntaxKind.StaticKeyword)).NormalizeWhitespace()));
        const string harness = """
            global using System;
            global using static SWLOR.NWN.API.NWScript.NWScript;
            using System.Collections.Generic;
            using SWLOR.Game.Server.Service.GuiService;

            public static class NuiBoundary
            {
                public static readonly Dictionary<string, object> ClientBinds = new();
                public static readonly List<(string Name, object Value)> Sent = new();

                public static object NuiGetBind(uint player, int token, string name) => ClientBinds[name];
                public static void NuiSetBind(uint player, int token, string name, object value)
                {
                    ClientBinds[name] = value;
                    Sent.Add((name, value));
                }
                public static void NuiSetBindWatch(uint player, int token, string name, bool watch) { }
                public static void NuiSetGroupLayout(uint player, int token, string element, object layout) { }
                public static SWLOR.NWN.API.NWScript.Enum.JsonType JsonGetType(object json) =>
                    SWLOR.NWN.API.NWScript.Enum.JsonType.Integer;
                public static object JsonInt(int value) => value;
                public static object JsonParse(string json) => json;
                public static bool GetIsObjectValid(uint target) => true;
                public static void DelayCommand(float seconds, Action action) => action();
            }

            namespace SWLOR.Game.Server.Service.GuiService
            {
                public class GuiPropertyConverter
                {
                    public object ToJson(object value) => value;
                    public object ToObject(object json, Type type) => json;
                }
            }

            public sealed class HarnessViewModel : GuiViewModelBase<HarnessViewModel, GuiPayloadBase>
            {
                public bool IsSetterBroken;
                public readonly List<string> Applied = new();

                public int Choice
                {
                    get => Get<int>();
                    set
                    {
                        Set(value);
                        if (IsSetterBroken)
                            throw new KeyNotFoundException("The setter failed.");
                    }
                }

                protected override void Initialize(GuiPayloadBase initialPayload) { }
                protected override void OnClientPropertyUpdated(string propertyName) => Applied.Add(propertyName);
            }

            public static class Harness
            {
                private static HarnessViewModel _model;

                public static void Open()
                {
                    NuiBoundary.ClientBinds.Clear();
                    _model = new HarnessViewModel();
                    var type = typeof(GuiViewModelBase<HarnessViewModel, GuiPayloadBase>);
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    type.GetProperty("Player", flags).SetValue(_model, 10u);
                    type.GetProperty("WindowToken", flags).SetValue(_model, 1);
                    _model.Choice = 1;
                    NuiBoundary.Sent.Clear();
                }

                public static void BreakSetter(bool isBroken) => _model.IsSetterBroken = isBroken;
                public static void PickOnClient(int value)
                {
                    NuiBoundary.ClientBinds["Choice"] = value;
                    _model.UpdatePropertyFromClient("Choice");
                }
                public static void ChangeOnServer(int value) => _model.Choice = value;
                public static int Value() => _model.Choice;
                public static int AppliedCount() => _model.Applied.Count;
                public static (string, object)[] SentBinds() => NuiBoundary.Sent.ToArray();
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("GuiClientUpdateHarness",
            [CSharpSyntaxTree.ParseText(harness), CSharpSyntaxTree.Create(source)],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine,
            result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        _harness = Assembly.Load(stream.ToArray()).GetType("Harness")!;
    }

    [SetUp]
    public void OpenWindow() => Call("Open");

    [Test]
    public void ServerChangeAfterAFailedSetter_ReachesTheClient()
    {
        Call("BreakSetter", true);
        var pick = () => Call("PickOnClient", 5);

        pick.Should().Throw<TargetInvocationException>("the event handler above logs the setter's error")
            .WithInnerException<KeyNotFoundException>().WithMessage("The setter failed.");
        SentBinds().Should().BeEmpty("the client already shows its own pick");
        Call("AppliedCount").Should().Be(0, "a failed update is not reported as applied");

        Call("BreakSetter", false);
        Call("ChangeOnServer", 2);

        SentBinds().Should().Equal(("Choice", (object)2));
    }

    [Test]
    public void SuccessfulClientUpdate_IsNotEchoedAndLaterServerChangesAreSent()
    {
        Call("PickOnClient", 5);

        Call("Value").Should().Be(5);
        Call("AppliedCount").Should().Be(1);
        SentBinds().Should().BeEmpty("echoing the pick would loop between client and server");

        Call("ChangeOnServer", 2);

        SentBinds().Should().Equal(("Choice", (object)2));
    }

    private (string, object)[] SentBinds() => ((string, object)[])Call("SentBinds")!;

    /// <summary>Calls the harness and lets only the harness's own exceptions through.</summary>
    private object? Call(string method, params object[] arguments) =>
        _harness.GetMethod(method)!.Invoke(null, BindingFlags.DoNotWrapExceptions, null, arguments, null);
}
