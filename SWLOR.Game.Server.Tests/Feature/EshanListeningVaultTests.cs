using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.ConversationService;

namespace SWLOR.Game.Server.Tests.Feature
{
    public class EshanListeningVaultTests
    {
        [Test]
        public void TheSurveyKeyAndTheSoundCaptionDescribeTheSameResponse()
        {
            var survey = LoadGraph("esh_vd_survey");
            var resonator = LoadGraph("esh_vd_resonator");
            Assert.That(ConversationGraphValidator.Validate(survey), Is.Empty);
            Assert.That(ConversationGraphValidator.Validate(resonator), Is.Empty);
            Assert.That(survey.Nodes["field-log"].Text.Any(line =>
                line.Text.Contains("[One long metallic ring] Deep seam.", StringComparison.Ordinal)), Is.True);
            Assert.That(resonator.Nodes["listen"].SoundResref, Is.EqualTo("as_sw_x2gong1"));
            Assert.That(resonator.Nodes["listen"].Text.First().Text, Is.EqualTo("[Sound: one long metallic ring.]"));
            Assert.That(resonator.Choices["strike"].Next.Single().TargetNodeId, Is.EqualTo("listen"));
            Assert.That(resonator.Choices["replay"].Next.Single().TargetNodeId, Is.EqualTo("listen"));
            Assert.That(resonator.Choices["loose-stone"].Next.Single().TargetNodeId, Is.EqualTo("mismatch"));
            Assert.That(resonator.Choices["dust"].Next.Single().TargetNodeId, Is.EqualTo("mismatch"));
            Assert.That(resonator.Choices["retry"].Next.Single().TargetNodeId, Is.EqualTo("listen"));
            Assert.That(resonator.Choices["deep-seam"].Next.Single().TargetNodeId, Is.EqualTo("match"));
            Assert.That(resonator.Nodes["match"].Text.Any(line =>
                line.Text.Contains("Force nexus", StringComparison.Ordinal)), Is.True);
            Assert.That(new[] { survey, resonator }.All(graph =>
                graph.Nodes.Values.All(node => node.OnEnterActions.Count == 0) &&
                graph.Choices.Values.All(choice => choice.Actions.Count == 0)), Is.True,
                "The vault provides lore only and must not give items, move players, or change global state.");
        }

        [TestCase("esh_vd_survey", "swd_datap001")]
        [TestCase("esh_vd_resonator", "slc_rustterm")]
        public void VaultPropsUseStockDialogAndLeaveTheThreeTeleportersInvisible(string tag, string model)
        {
            var area = JObject.Parse(File.ReadAllText(Path.Combine(FindRoot(), "Module", "git", "esh_ruindescent.git.json")));
            var props = area["Placeable List"]!["value"]!.Children<JObject>().ToArray();
            var prop = props.Single(candidate => (string?)candidate["Tag"]?["value"] == tag);
            Assert.That((string?)prop["Conversation"]?["value"], Is.EqualTo(tag));
            Assert.That((string?)prop["OnUsed"]?["value"], Is.EqualTo("dialog_start"));
            Assert.That((string?)prop["TemplateResRef"]?["value"], Is.EqualTo(model));
            Assert.That((int?)prop["Useable"]?["value"], Is.EqualTo(1));
            var transitions = props.Where(candidate => (string?)candidate["OnUsed"]?["value"] == "teleport").ToArray();
            Assert.That(transitions, Has.Length.EqualTo(3));
            Assert.That(transitions.All(candidate => (int?)candidate["Appearance"]?["value"] == 479), Is.True);
        }

        private static ConversationGraph LoadGraph(string id) =>
            JsonConvert.DeserializeObject<ConversationGraph>(File.ReadAllText(Path.Combine(
                FindRoot(), "SWLOR.Game.Server", "ConversationData", id + ".conversation.json")))!;

        private static string FindRoot()
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Module")))
                directory = directory.Parent;
            return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
        }
    }
}
