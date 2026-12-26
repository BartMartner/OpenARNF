using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Edits a gate within what its door or path was authored to carry: only the damage types it opens to, only the
/// abilities it supports. The jump is shown, not edited. A resistance is offered only where the gate may carry
/// one: on traversal paths, never on doors. One toggle per ability in <see cref="GatedAbilities.inRollOrder"/>,
/// in that order.
/// </summary>
public sealed class GateEditorView : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _title;
    [SerializeField] private GameObject _damageRow;
    [SerializeField] private ChoiceButton _damage;
    [SerializeField] private TextMeshProUGUI _jump;
    [SerializeField] private Toggle[] _abilities = Array.Empty<Toggle>();
    [SerializeField] private GameObject _resistanceRow;
    [SerializeField] private ChoiceButton _resistance;

    private static readonly EnvironmentalEffect[] Resistances =
        new[] { EnvironmentalEffect.None }.Concat(MapMakerInspector.TraversalEnvironments).ToArray();
    private static readonly List<string> ResistanceNames = Resistances.Select(r => r.ToString()).ToList();

    /// <summary>Shows a gate; <paramref name="apply"/> receives each edit as a copy of the requirements with it made.</summary>
    public void Bind(string title, TraversalRequirements requirements, TraversalLimitations limitations,
        bool allowResistance, Action<TraversalRequirements> apply)
    {
        gameObject.SetActive(limitations != null);
        if (limitations == null) return;

        _title.gameObject.SetActive(!string.IsNullOrEmpty(title));
        _title.text = title;

        void Edit(Action<TraversalRequirements> change)
        {
            var edited = new TraversalRequirements(requirements);
            change(edited);
            apply(edited);
        }

        var damageTypes = Enum.GetValues(typeof(DamageType)).Cast<DamageType>()
            .Where(d => limitations.supportedDamageTypes.HasFlag(d)).ToArray();
        _damageRow.SetActive(limitations.supportedDamageTypes != 0);
        _damage.Set(damageTypes.Select(d => d.ToString()).ToList(), Mathf.Max(0, Array.IndexOf(damageTypes, requirements.requiredDamageType)),
            i => Edit(r => r.requiredDamageType = damageTypes[i]));

        _jump.text = "Jump " + (limitations.requiredJumpHeight > 0 ? limitations.requiredJumpHeight.ToString("0.##") : "none");

        for (var i = 0; i < _abilities.Length && i < GatedAbilities.inRollOrder.Length; i++)
        {
            var ability = GatedAbilities.inRollOrder[i];
            var toggle = _abilities[i];
            var shown = limitations.Supports(ability) || limitations.Requires(ability);
            toggle.gameObject.SetActive(shown);
            toggle.onValueChanged.RemoveAllListeners();
            toggle.SetIsOnWithoutNotify(requirements.Requires(ability) || limitations.Requires(ability));
            toggle.interactable = !limitations.Requires(ability);
            toggle.onValueChanged.AddListener(on => Edit(r => r.SetRequires(ability, on)));
        }

        _resistanceRow.SetActive(allowResistance);
        if (!allowResistance) return;

        _resistance.Set(ResistanceNames, Mathf.Max(0, Array.IndexOf(Resistances, requirements.requiredEnvironmentalResistance)),
            i => Edit(r => r.requiredEnvironmentalResistance = Resistances[i]));
    }
}
