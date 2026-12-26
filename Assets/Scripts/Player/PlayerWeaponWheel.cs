using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Which energy weapon is equipped, and the radial selector that chooses it. The blaster is slot zero
/// on the wheel and is represented by having nothing selected, which is why the index maths works over
/// energyWeapons.Count + 1 slices and returns -1 for the blaster.
/// </summary>
public class PlayerWeaponWheel : MonoBehaviour
{
    public AudioClip weaponFail;
    public List<PlayerEnergyWeapon> energyWeapons = new();

    public Action onSelectedWeaponChanged;

    private Player _player;
    private PlayerEnergyWeapon _selected;
    public PlayerEnergyWeapon selected => _selected;

    private void Awake()
    {
        _player = GetComponent<Player>();
    }

    private int _selectedIndex;
    public int selectedIndex { get => _selectedIndex; set => _selectedIndex = value; }


    //held here rather than passed in, because PlayerManager ticks the wheel while the player is
    //paused and disabled, when whatever was last held must still apply
    public bool wheelToggle { get; set; }

    public void Tick(IPlayerInput _controller)
    {
        if (energyWeapons.Count > 0)
        {
            var map = Automap.Of(_player);
            var automap = map && map.expanded;
            var wheelIndex = automap ? -99 : GetWheelIndex(_controller);

            if (_controller.GetButtonDown("WeaponsCancel"))
            {
                if (_selected != null) Select(-1);
            }
            else if (wheelIndex >= -1)
            {
                if (_selectedIndex != wheelIndex || (!_selected && wheelIndex >= 0))
                {
                    Select(wheelIndex);
                }
            }
            else if (_controller.GetButtonDown("PageRight"))
            {
                if (_controller.GetButton("PageLeft"))
                {
                    if (_selected != null) Select(-1);
                }
                else if (_selected == null)
                {
                    Select(0);
                }
                else
                {
                    Select(_selectedIndex + 1);
                }
            }
            else if (_controller.GetButtonDown("PageLeft"))
            {
                if (_controller.GetButton("PageRight"))
                {
                    if (_selected != null) Select(-1);
                }
                else if (_selected == null)
                {
                    Select(energyWeapons.Count - 1);
                }
                else
                {
                    Select(_selectedIndex - 1);
                }
            }

            if (_selected != null) { _selected.Update(); }
        }
    }

    public int GetWheelIndex(IPlayerInput _controller)
    {
        float weaponWheelX, weaponWheelY;
        if (wheelToggle)
        {
            weaponWheelX = _controller.GetAxis("Horizontal");
            weaponWheelY = _controller.GetAxis("Vertical");
        }
        else
        {
            weaponWheelX = _controller.GetAxis("WeaponsHorizontal");
            weaponWheelY = _controller.GetAxis("WeaponsVertical");
        }

        return ResolveWheelIndex(weaponWheelX, weaponWheelY, energyWeapons.Count, wheelToggle);
    }

    /// <summary>
    /// Maps a stick direction onto a wheel slot. The wheel has one slice per weapon plus one for the
    /// blaster, which sits at the top and returns -1; -99 means the stick is not pushed far enough to
    /// be a selection at all. Pure, so it can be tested without an input device.
    /// </summary>
    public static int ResolveWheelIndex(float weaponWheelX, float weaponWheelY, int weaponCount, bool toggle)
    {
        var wheel = new Vector2(weaponWheelX, weaponWheelY);
        if (wheel.magnitude > 0.5f || toggle)
        {
            var eCount = weaponCount + 1;
            var dir = wheel.normalized;
            var angle = Vector2.SignedAngle(Vector2.up, dir);
            if (angle < 0) { angle = -angle; }
            else { angle = 360 - angle; }
            var sliceSize = 360 / eCount;
            var modAngle = angle + (sliceSize * 0.5f);
            if (modAngle >= 360) { modAngle = modAngle - 360; }
            var t = modAngle / 360f;
            var w = (int)(eCount * t) - 1;
            return w;
        }
        return -99;
    }

    public void Select(int index)
    {
        if (_selected != null)
        {
            //This allows necroluminant spray to use the ResetLight method without it thinking _selected is NecroLuminantSpray
            var weapon = _selected;
            _selected = null;
            weapon.OnDeselect();
        }

        if (index < 0 || index >= energyWeapons.Count)
        {
            _selectedIndex = 0;
            _selected = null;
        }
        else
        {
            _selectedIndex = index;
            _selected = energyWeapons[_selectedIndex];
            _selected.OnSelect();
        }

        if (onSelectedWeaponChanged != null)
        {
            onSelectedWeaponChanged();
        }
    }

    public void ClearSelection()
    {
        _selected = null;
    }

    private void OnDestroy() => DestroyAll();

    public void DestroyAll()
    {
        ClearSelection();
        foreach (var weapon in energyWeapons) { Destroy(weapon); }
        energyWeapons.Clear();
    }
}
