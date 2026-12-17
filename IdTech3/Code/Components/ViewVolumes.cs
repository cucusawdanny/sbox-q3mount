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
	float _wobble;
	bool _warped;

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

		// under water the view breathes: the angle across grows by a degree while the angle up shrinks by one, and back
		// (0.4 times a second). The camera's own field of view is left alone, the projection carries the change.
		_wobble = liquid ? MathF.Sin( Time.Now * 0.4f * MathF.PI * 2 ) : 0;
		if ( liquid )
		{
			var m = camera.ProjectionMatrix;
			float across = 2 * MathF.Atan( 1 / m.M11 ) * 180 / MathF.PI, up = 2 * MathF.Atan( 1 / m.M22 ) * 180 / MathF.PI;
			m.M11 = 1 / MathF.Tan( (across + _wobble) * 0.5f * MathF.PI / 180 );
			m.M22 = 1 / MathF.Tan( (up - _wobble) * 0.5f * MathF.PI / 180 );
			camera.CustomProjectionMatrix = m;
			_warped = true;
		}
		else if ( _warped )
		{
			camera.CustomProjectionMatrix = null;
			_warped = false;
		}
		Underwater = liquid;

		if ( fog is { } f )
		{
			_view.DistanceRange = new( 0, f.Depth );
			_view.Color = new Color( f.Colour.x, f.Colour.y, f.Colour.z );
		}
		TintModels( at, fog is null );
		if ( _view.Enabled != (fog is not null) )
		{
			_view.Enabled = fog is not null;
			if ( Global.IsValid() ) Global.Enabled = fog is null;
		}
	}

	readonly Dictionary<ModelRenderer, Color> _original = [];
	List<ModelRenderer> _models = [];
	float _nextScan;
	bool _tinted;

	/// <summary>How much of the way from the camera to the point is inside the volume.</summary>
	public static float Through( Volume volume, Vector3 from, Vector3 to )
	{
		float t0 = 0, t1 = 1;
		foreach ( var side in volume.Sides )
		{
			float a = Vector3.Dot( side.Normal, from ) - side.Distance, b = Vector3.Dot( side.Normal, to ) - side.Distance;
			if ( a > 0 && b > 0 ) return 0;
			if ( a <= 0 && b <= 0 ) continue;
			float t = a / (a - b);
			if ( a > 0 ) t0 = MathF.Max( t0, t ); else t1 = MathF.Min( t1, t );
			if ( t0 >= t1 ) return 0;
		}
		return (t1 - t0) * (to - from).Length;
	}

	/// <summary>
	/// A model inside a fog brush seen from outside it cannot be fogged by the scene fog, so it is darkened
	/// towards the fog colour by how much of the view ray runs through the brush.
	/// </summary>
	void TintModels( Vector3 eye, bool outside )
	{
		if ( !outside && !_tinted ) return;
		if ( Time.Now >= _nextScan )
		{
			_nextScan = Time.Now + 0.5f;
			_models = Scene.GetAllComponents<Bot>().Select( c => c.GameObject )
				.Concat( Scene.GetAllComponents<ItemBob>().Select( c => c.GameObject.Parent ?? c.GameObject ) )
				.Concat( Scene.GetAllComponents<Q3PlayerModel>().Select( c => c.GameObject ) )
				.Distinct().SelectMany( g => g.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) ).ToList();
			foreach ( var gone in _original.Keys.Where( r => !r.IsValid() ).ToList() ) _original.Remove( gone );
		}

		_tinted = false;
		foreach ( var r in _models )
		{
			if ( !r.IsValid() ) continue;
			if ( !_original.TryGetValue( r, out var original ) ) _original[r] = original = r.Tint;
			var colour = original;
			var bounds = r.Bounds; var middle = bounds.Center; var feet = middle - Vector3.Up * (bounds.Size.z * 0.5f - 2);
			if ( outside )
			{
				float k = 0; Volume best = null;
				foreach ( var v in Volumes )
				{
					if ( v.Liquid || v.Depth <= 0 ) continue;
					float f = MathF.Min( 1, (Through( v, eye, feet ) + Through( v, eye, middle )) * 0.5f / v.Depth );
					if ( f > k ) { k = f; best = v; }
				}
				if ( best is not null )
				{
					colour = original * Color.Lerp( Color.White, new Color( best.Colour.x, best.Colour.y, best.Colour.z ), k );
					_tinted = true;
				}
			}
			if ( r.Tint != colour ) r.Tint = colour;
		}
	}
}
