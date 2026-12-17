using Sandbox.Rendering;
namespace IdTech3;

/// <summary>
/// What the camera sees when it is inside a liquid or a fog volume: Quake III wobbles the field of view under
/// water, slime and lava (one degree, 0.4 times a second), and inside a fog brush everything, models too,
/// is fogged with that brush's colour and opaque depth.
/// </summary>
[Title( "idTech3 View Volumes" ), Category( "idTech3" ), Icon( "pool" )]
public sealed class ViewVolumes : Component
{
	public sealed class Volume
	{
		public List<Plane> Sides { get; set; } = [];
		public bool Liquid { get; set; }
		public Vector3 Colour { get; set; }
		public float Depth { get; set; }
	}

	public sealed class Plane
	{
		public Vector3 Normal { get; set; }
		public float Distance { get; set; }
	}

	/// <summary>Saved with the scene, which the map is turned into before it is played.</summary>
	[Property] public List<Volume> Volumes { get; set; } = [];

	Fog Global => GameObject.GetComponent<Fog>();

	Fog _view;
	float _wobble, _written = -1;

	public static bool Contains( Volume volume, Vector3 point )
	{
		foreach ( var side in volume.Sides )
			if ( Vector3.Dot( side.Normal, point ) - side.Distance > 0.01f ) return false;
		return volume.Sides.Count > 0;
	}

	public bool Underwater { get; private set; }
	public float FovOffset => _wobble;
	public bool Fogged => _view.IsValid() && _view.Enabled;

	protected override void OnEnabled()
	{
		if ( _view.IsValid() ) return;
		var go = GameObject.Children.FirstOrDefault( c => c.Name == "view fog" ) ?? new GameObject( GameObject, false, "view fog" );
		_view = go.GetComponent<Fog>() ?? go.AddComponent<Fog>();
		_view.FogEnabled = true;
		_view.Mode = FogMode.Distance;
		_view.DistanceMetric = FogDistanceMetric.ViewDepth;
		_view.MaximumOpacity = 1;
		_view.FalloffExponent = 1;
		_view.ColorSource = FogColorSource.Constant;
		_view.SunLightingEnabled = false;
		_view.Enabled = false;
		go.Enabled = true;
	}

	protected override void OnPreRender()
	{
		var camera = Scene.Camera;
		if ( !camera.IsValid() || !_view.IsValid() ) return;
		var at = camera.WorldPosition;

		bool liquid = false;
		Volume fog = null;
		foreach ( var v in Volumes )
		{
			if ( v.Liquid ? liquid : fog is not null ) continue;
			if ( !Contains( v, at ) ) continue;
			if ( v.Liquid ) liquid = true;
			else fog = v;
		}

		// the field of view is the game's own, put back before the wobble is added again
		// (when the player controller sets it again every frame, nothing of ours is left to take off)
		float game = MathF.Abs( camera.FieldOfView - _written ) < 0.0001f ? camera.FieldOfView - _wobble : camera.FieldOfView;
		_wobble = liquid ? MathF.Sin( Time.Now * 0.4f * MathF.PI * 2 ) : 0;
		camera.FieldOfView = _written = game + _wobble;
		Underwater = liquid;

		if ( fog is { } f )
		{
			_view.DistanceRange = new( 0, f.Depth );
			_view.Color = new Color( f.Colour.x, f.Colour.y, f.Colour.z );
		}
		if ( _view.Enabled != (fog is not null) )
		{
			_view.Enabled = fog is not null;
			if ( Global.IsValid() ) Global.Enabled = fog is null;
		}
	}
}
