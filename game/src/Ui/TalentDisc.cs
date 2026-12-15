using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>A kart talent's sticker disc (<see cref="TalentArt.Disc"/>) as a Control.</summary>
public partial class TalentDisc : Control
{
    private int _talent;

    public TalentDisc(int talent, float size = 64)
    {
        _talent = talent;
        CustomMinimumSize = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;     // the 3D icons (Icons3D) are drawn well below their 512 px
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }

    public TalentDisc() : this(0) { }

    public int Talent { get => _talent; set { _talent = value; QueueRedraw(); } }

    public override void _Draw()
    {
        float r = Mathf.Min(Size.X, Size.Y) / 2f;
        TalentArt.Disc(this, _talent, Size / 2, r * 0.94f);
    }
}
