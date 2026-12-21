using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>Items turn and float, as they do in the game.</summary>
[Title( "idTech3 Item Bob" ), Category( "idTech3" ), Icon( "autorenew" )]
public sealed class ItemBob : Component, IQ3Body
{
	/// <summary>The second model some items wear: the bubble round health, the ring round a powerup.</summary>
	static readonly Dictionary<string, string> Extra = new()
	{
		["item_health_small"] = "models/powerups/health/small_sphere.md3",
		["item_health"] = "models/powerups/health/medium_sphere.md3",
		["item_health_large"] = "models/powerups/health/large_sphere.md3",
		["item_health_mega"] = "models/powerups/health/mega_sphere.md3",
		["item_quad"] = "models/powerups/instant/quad_ring.md3",
		["item_haste"] = "models/powerups/instant/haste_ring.md3",
		["item_regen"] = "models/powerups/instant/regen_ring.md3",
		["item_invis"] = "models/powerups/instant/invis_ring.md3",
		["item_enviro"] = "models/powerups/instant/enviro_ring.md3",
		["item_flight"] = "models/powerups/instant/flight_ring.md3",
	};

	float _seed;
	bool _weapon;
	Vector3 _center;

	/// <summary>Quake III draws an item bobbing and turning, a weapon half as big again and turning about its middle.</summary>
	public static GameObject Attach( GameObject spot, GameData game, string className, string model )
	{
		if ( game is null || model is null ) return null;
		// Some maps name the ring as the item's model: the main model is the one without "_ring".
		if ( model.EndsWith( "_ring.md3" ) && game.Fs.Exists( model.Replace( "_ring.md3", ".md3" ) ) ) model = model.Replace( "_ring.md3", ".md3" );
		if ( !game.Fs.Exists( model ) ) return null;
		var main = Model.Load( game.FileResourcePath( model, ".vmdl" ) );
		if ( main is null or { IsError: true } ) return null;

		var visual = new GameObject( spot, true, "item" );
		visual.AddComponent<ModelRenderer>().Model = main;
		if ( Extra.TryGetValue( className, out var extra ) && game.Fs.Exists( extra ) && Model.Load( game.FileResourcePath( extra, ".vmdl" ) ) is { IsError: false } second )
		{
			var layer = new GameObject( visual, true, "extra" );
			var shell = layer.AddComponent<ModelRenderer>(); shell.Model = second; shell.RenderType = ModelRenderer.ShadowRenderType.Off; // the bubble casts no shadow in the game
		}

		var bob = visual.AddComponent<ItemBob>();
		bob._seed = 0.005f + (MathF.Abs( spot.WorldPosition.x * 7 + spot.WorldPosition.y * 13 ) % 100) * 0.00001f;
		bob._weapon = className.StartsWith( "weapon_" );
		if ( bob._weapon )
		{
			bob._center = main.Bounds.Center;
			visual.LocalScale = 1.5f;
		}
		return visual;
	}

	protected override void OnUpdate()
	{
		if ( _seed <= 0 ) _seed = 0.005f + (MathF.Abs( WorldPosition.x * 7 + WorldPosition.y * 13 ) % 100) * 0.00001f;
		float ms = Time.Now * 1000;
		var spin = Rotation.FromYaw( ms % 2048 * 360 / 2048 );
		LocalRotation = spin;
		var offset = Vector3.Up * U( 4 + MathF.Cos( (ms + 1000) * _seed ) * 4 );
		LocalPosition = _weapon ? offset - spin * (_center * 1.5f) : offset;
	}
}
