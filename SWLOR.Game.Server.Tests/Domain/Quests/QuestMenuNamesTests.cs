using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Feature.DialogDefinition;

namespace SWLOR.Game.Server.Tests.Domain.Quests;

/// <summary>The quest logic starts its menus by name without naming the dialog types; each name is the type name the dialog is registered under.</summary>
[TestFixture]
public class QuestMenuNamesTests
{
    [Test]
    public void QuestRewardSelection_equals_the_name_of_its_dialog()
    {
        QuestMenuNames.QuestRewardSelection.Should().Be(nameof(QuestRewardSelectionDialog));
    }
}
