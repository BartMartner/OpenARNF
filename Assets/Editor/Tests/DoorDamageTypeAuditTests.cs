using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Tests for the door damage type audit.
///
/// The rule itself is one line; what can go wrong is the reading. A door's values are a prefab default with
/// the instance's overrides laid over them, and the corpus carries two prefab serialisations, two line
/// endings, and instances whose override list mixes the trigger's fields with the Transform's and the
/// Door's. Each of those is a way to silently report nothing, which is the same thing a clean corpus looks
/// like - so they are what is pinned here.
/// </summary>
[TestFixture]
public class DoorDamageTypeAuditTests
{
    private const string ScriptGuid = "292a0a99bd0a74b4c949e58325477837";
    private const string PrefabGuid = "db99751ad71a8044c9432d22f78db98d";
    private const string TriggerAnchor = "11408484";

    /// <summary>The trigger as the door prefabs ship it: not skipping, and an exit that refuses Velocity.</summary>
    private static string PrefabText(int skip = 0, int supportedDamageTypes = -5)
    {
        return string.Join("\n",
            "%YAML 1.1",
            "--- !u!1 &109822",
            "GameObject:",
            "  m_Name: Trigger",
            "--- !u!114 &" + TriggerAnchor,
            "MonoBehaviour:",
            "  m_GameObject: {fileID: 109822}",
            "  m_Script: {fileID: 11500000, guid: " + ScriptGuid + ", type: 3}",
            "  skipAssigningDoorDamageType: " + skip,
            "  direction: 8",
            "  localGridPosition:",
            "    x: 0",
            "    y: 0",
            "  requiredExitLimitations:",
            "    supportedDamageTypes: " + supportedDamageTypes,
            "    requiredJumpHeight: 0",
            "  ready: 0",
            "--- !u!114 &11477684",
            "MonoBehaviour:",
            "  m_Script: {fileID: 11500000, guid: 8fe029037a9bbb84a8eb5d016093c65f, type: 3}",
            "  immunities: 4",
            "");
    }

    private static List<DoorDamageTypeAudit.DoorPrefab> Prefabs(int skip = 0, int supportedDamageTypes = -5)
    {
        return DoorDamageTypeAudit.ReadDoorPrefab(PrefabText(skip, supportedDamageTypes),
            "Assets/Prefabs/Doors/DoorLeft.prefab", PrefabGuid, ScriptGuid);
    }

    private static string Modification(string anchor, string guid, string propertyPath, string value)
    {
        return string.Join("\n",
            "    - target: {fileID: " + anchor + ", guid: " + guid + ", type: 3}",
            "      propertyPath: " + propertyPath,
            "      value: " + value,
            "      objectReference: {fileID: 0}");
    }

    /// <summary>A scene holding one door instance, in the serialisation most of the corpus uses.</summary>
    private static string SceneText(params string[] modifications)
    {
        return string.Join("\n",
            "%YAML 1.1",
            "--- !u!1001 &1705399469",
            "PrefabInstance:",
            "  m_ObjectHideFlags: 0",
            "  m_Modification:",
            "    m_TransformParent: {fileID: 1732857219}",
            "    m_Modifications:",
            string.Join("\n", modifications),
            "    m_RemovedComponents: []",
            "  m_SourcePrefab: {fileID: 100100000, guid: " + PrefabGuid + ", type: 3}",
            "--- !u!1 &1716004759",
            "GameObject:",
            "  m_Name: CeilingCap",
            "");
    }

    /// <summary>The same scene as the templates and greybox rooms write it, before Unity's prefab rewrite.</summary>
    private static string LegacySceneText(params string[] modifications)
    {
        return string.Join("\n",
            "%YAML 1.1",
            "--- !u!1001 &1705399469",
            "Prefab:",
            "  m_ObjectHideFlags: 0",
            "  m_Modification:",
            "    m_TransformParent: {fileID: 1732857219}",
            "    m_Modifications:",
            string.Join("\n", modifications),
            "    m_RemovedComponents: []",
            "  m_ParentPrefab: {fileID: 100100000, guid: " + PrefabGuid + ", type: 2}",
            "--- !u!1 &1716004759",
            "GameObject:",
            "  m_Name: CeilingCap",
            "");
    }

    private static DoorDamageTypeAudit.DoorAuthoring OnlyDoor(string sceneText,
        List<DoorDamageTypeAudit.DoorPrefab> prefabs = null)
    {
        var doors = DoorDamageTypeAudit.ReadScene(sceneText, "Room01", prefabs ?? Prefabs());
        Assert.AreEqual(1, doors.Count, "expected exactly one door in the scene");
        return doors[0];
    }

    // ---- the rule ------------------------------------------------------------------------------------

    /// <summary>
    /// Both halves are load-bearing. An ordinary door refusing Velocity is the point of
    /// Constants.standardDoorImmunities, so the narrow exit only means something once the door is keeping
    /// what the room authored.
    /// </summary>
    [Test]
    public void OnlyASkippingDoorIsJudgedOnWhetherItsExitSupportsVelocity()
    {
        var ordinary = new DoorDamageTypeAudit.DoorAuthoring
        {
            skipAssigningDoorDamageType = false,
            supportedDamageTypes = (DamageType)(-5),
        };

        var skipping = new DoorDamageTypeAudit.DoorAuthoring
        {
            skipAssigningDoorDamageType = true,
            supportedDamageTypes = (DamageType)(-5),
        };

        Assert.IsFalse(DoorDamageTypeAudit.ExitRefusesVelocity(ordinary));
        Assert.IsTrue(DoorDamageTypeAudit.ExitRefusesVelocity(skipping));
    }

    [Test]
    public void ASkippingDoorWhoseExitSupportsVelocityIsFine()
    {
        var widened = new DoorDamageTypeAudit.DoorAuthoring
        {
            skipAssigningDoorDamageType = true,
            supportedDamageTypes = (DamageType)254,
        };

        Assert.IsTrue(widened.supportedDamageTypes.HasFlag(DamageType.Velocity));
        Assert.IsFalse(DoorDamageTypeAudit.ExitRefusesVelocity(widened));
    }

    // ---- reading a prefab ----------------------------------------------------------------------------

    [Test]
    public void APrefabsTriggerIsReadWithTheFileIdAnOverrideWillName()
    {
        var prefab = Prefabs().Single();

        Assert.AreEqual(TriggerAnchor, prefab.triggerAnchor);
        Assert.AreEqual(PrefabGuid, prefab.guid);
        Assert.AreEqual("DoorLeft", prefab.name);
        Assert.AreEqual(Direction.Left, prefab.direction);
        Assert.IsFalse(prefab.skipAssigningDoorDamageType);
        Assert.AreEqual(-5, (int)prefab.supportedDamageTypes,
            "the nested supportedDamageTypes, not the Door's immunities further down the file");
    }

    // ---- reading a scene -----------------------------------------------------------------------------

    /// <summary>
    /// The case the audit exists for, and the one an override-only scan would miss: the instance says it
    /// skips and says nothing about the exit, so the exit is the prefab's, which refuses Velocity.
    /// </summary>
    [Test]
    public void ADoorInheritsTheExitItDidNotOverride()
    {
        var door = OnlyDoor(SceneText(
            Modification(TriggerAnchor, PrefabGuid, "skipAssigningDoorDamageType", "1")));

        Assert.IsTrue(door.skipAssigningDoorDamageType);
        Assert.AreEqual(-5, (int)door.supportedDamageTypes);
        Assert.IsTrue(DoorDamageTypeAudit.ExitRefusesVelocity(door));
    }

    [Test]
    public void AnOverriddenExitWins()
    {
        var door = OnlyDoor(SceneText(
            Modification(TriggerAnchor, PrefabGuid, "skipAssigningDoorDamageType", "1"),
            Modification(TriggerAnchor, PrefabGuid, "requiredExitLimitations.supportedDamageTypes", "254"),
            Modification(TriggerAnchor, PrefabGuid, "localGridPosition.y", "2")));

        Assert.AreEqual(254, (int)door.supportedDamageTypes);
        Assert.AreEqual(2, door.localGridPosition.y);
        Assert.IsFalse(DoorDamageTypeAudit.ExitRefusesVelocity(door));
    }

    /// <summary>
    /// An instance overrides its Transform and its Door in the same list as its trigger, and the fields do
    /// not have unique names across components. Reading one by name alone is how the audit would quietly
    /// start answering with somebody else's value.
    /// </summary>
    [Test]
    public void AnOverrideOnAnotherComponentIsNotReadAsTheTriggers()
    {
        var door = OnlyDoor(SceneText(
            Modification(TriggerAnchor, PrefabGuid, "skipAssigningDoorDamageType", "1"),
            Modification("473922", PrefabGuid, "direction", "1"),
            Modification("11477684", PrefabGuid, "requiredExitLimitations.supportedDamageTypes", "254")));

        Assert.AreEqual(Direction.Left, door.direction, "the prefab's direction, not the Transform's");
        Assert.AreEqual(-5, (int)door.supportedDamageTypes, "the prefab's exit, not the Door's override");
        Assert.IsTrue(DoorDamageTypeAudit.ExitRefusesVelocity(door));
    }

    /// <summary>
    /// The templates and greybox rooms are still on the old serialisation. They are where a new room is
    /// copied from, so a value left wrong there propagates - and no export ever looks at a template.
    /// </summary>
    [Test]
    public void TheLegacyPrefabSerialisationIsReadToo()
    {
        var door = OnlyDoor(LegacySceneText(
            Modification(TriggerAnchor, PrefabGuid, "skipAssigningDoorDamageType", "1")));

        Assert.IsTrue(door.skipAssigningDoorDamageType);
        Assert.IsTrue(DoorDamageTypeAudit.ExitRefusesVelocity(door));
    }

    /// <summary>Three quarters of the room scenes are checked in with crlf endings.</summary>
    [Test]
    public void CarriageReturnsDoNotHideADoor()
    {
        var scene = SceneText(Modification(TriggerAnchor, PrefabGuid, "skipAssigningDoorDamageType", "1"))
            .Replace("\n", "\r\n");

        Assert.IsTrue(DoorDamageTypeAudit.ExitRefusesVelocity(OnlyDoor(scene)));
    }

    [Test]
    public void AnInstanceOfSomeOtherPrefabIsNotADoor()
    {
        var scene = SceneText(Modification(TriggerAnchor, PrefabGuid, "skipAssigningDoorDamageType", "1"))
            .Replace("m_SourcePrefab: {fileID: 100100000, guid: " + PrefabGuid,
                "m_SourcePrefab: {fileID: 100100000, guid: 6a01c7ed73f6d224cbea231fd682e7c7");

        Assert.IsEmpty(DoorDamageTypeAudit.ReadScene(scene, "Room01", Prefabs()));
    }

    [Test]
    public void ADoorWithNoOverridesAtAllIsStillCounted()
    {
        var door = OnlyDoor(SceneText(
            Modification("473922", PrefabGuid, "m_LocalPosition.x", "-11.5")));

        Assert.IsFalse(door.skipAssigningDoorDamageType);
        Assert.IsFalse(DoorDamageTypeAudit.ExitRefusesVelocity(door),
            "an ordinary door is recoloured by the generator, so its narrow exit is not a finding");
    }
}
