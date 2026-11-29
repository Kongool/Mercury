using System;
using System.Collections.Generic;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text.SeStringHandling;

namespace Mercury;

/// <summary>
/// In Eureka, tags enemy nameplates by how far above your Elemental Level they are:
/// +6 is peak EXP, +7 and +8 reduced peak EXP. Other enemies are left alone.
/// </summary>
public sealed class EurekaNameplates : IDisposable
{
    private static readonly SeString PeakTag = new SeStringBuilder().AddText(" [Peak EXP]").Build();
    private static readonly SeString ReducedTag = new SeStringBuilder().AddText(" [Reduced EXP]").Build();
    private static readonly SeString NoTag = new SeStringBuilder().Build();

    private readonly Configuration config;
    private readonly FieldProgress progress;

    public EurekaNameplates(Configuration config, FieldProgress progress)
    {
        this.config = config;
        this.progress = progress;
        Service.NamePlateGui.OnNamePlateUpdate += this.OnNamePlateUpdate;
    }

    private int lastLevel;

    /// <summary>Redraws the nameplates, e.g. after the setting is switched.</summary>
    public void Refresh() => Service.NamePlateGui.RequestRedraw();

    /// <summary>Called every frame: redraws the tags when your Elemental Level changes, since that moves every gap.</summary>
    public void Update()
    {
        var level = this.progress.Current.ElementalLevel;
        if (level == this.lastLevel)
            return;
        this.lastLevel = level;
        this.Refresh();
    }

    private void OnNamePlateUpdate(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        var zone = FieldZones.Current;
        var myLevel = Math.Min(this.progress.Current.ElementalLevel, FieldZones.EurekaRange(zone).Cap);
        if (!this.config.EurekaNameplateTags || FieldZones.OpOf(zone) != FieldOp.Eureka || myLevel <= 0)
            return;

        foreach (var h in handlers)
        {
            if (h.NamePlateKind != NamePlateKind.BattleNpcEnemy)
                continue;

            var tag = (Level(h) - myLevel) switch
            {
                6 => PeakTag,
                7 or 8 => ReducedTag,
                _ => null,
            };
            if (tag is not null)
                h.NameParts.TextWrap = (NoTag, tag);
        }
    }

    // The nameplate's level text ("Lv25") is the enemy's Elemental Level; 0 if it has none.
    private static int Level(INamePlateUpdateHandler h)
    {
        var level = 0;
        foreach (var ch in h.InfoView.LevelText.TextValue)
        {
            if (char.IsAsciiDigit(ch))
                level = (level * 10) + (ch - '0');
            else if (level > 0)
                break;
        }

        return level;
    }

    public void Dispose() => Service.NamePlateGui.OnNamePlateUpdate -= this.OnNamePlateUpdate;
}
