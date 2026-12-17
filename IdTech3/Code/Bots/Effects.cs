namespace IdTech3;

/// <summary>Removes its object after a while, playing its pictures on the way.</summary>
[Title( "idTech3 Effect" ), Category( "idTech3" ), Icon( "flare" )]
public sealed class Q3Effect : Component
{
	public float Life { get; set; } = 0.5f;
	public Sprite[] Frames { get; set; }

	TimeSince _age;

	protected override void OnStart() => _age = 0;

	protected override void OnUpdate()
	{
		if ( Frames is { Length: > 0 } && GetComponent<SpriteRenderer>() is { } sprite )
			sprite.Sprite = Frames[Math.Min( Frames.Length - 1, (int)(_age / Life * Frames.Length) )];
		if ( _age >= Life ) GameObject.Destroy();
	}
}

/// <summary>Beams, flashes and explosions, using the game's own pictures.</summary>
public static class Effects
{
	static readonly Dictionary<string, Texture> Pictures = new();

	/// <summary>A game picture as a texture, made once. The mounted .vtex loads too late for a short effect.</summary>
	static Texture Picture( GameData data, string name )
	{
		if ( data.FindImage( name ) is not { } path ) return null;
		var key = $"{data.Dir}/{path}";
		if ( !Pictures.TryGetValue( key, out var texture ) || !texture.IsValid() )
		{
			// decoded up front: a streamed texture arrives after a short effect is over
			var image = data.LoadImage( path )?.ToRgba();
			if ( image is null ) return null;
			Pictures[key] = texture = Texture.Create( image.Width, image.Height ).WithData( image.Pixels ).WithMips().Finish();
		}
		return texture;
	}

	static GameObject Make( string name, Vector3 at, float life )
	{
		var go = new GameObject( true, name ) { WorldPosition = at, Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
		go.Tags.Add( "missile" );
		go.AddComponent<Q3Effect>().Life = life;
		return go;
	}

	public static void Light( Vector3 at, Color colour, float radius, float life )
	{
		var light = Make( "flash", at, life ).AddComponent<PointLight>();
		light.LightColor = colour;
		light.Radius = radius;
		light.Shadows = false;
	}

	public static void Beam( Vector3 from, Vector3 to, Color colour, float width, float life )
	{
		var line = Make( "beam", from, life ).AddComponent<LineRenderer>();
		line.UseVectorPoints = true;
		line.VectorPoints = [from, to];
		line.Color = colour;
		line.Width = width;
		line.Additive = true;
		line.Lighting = false;
		line.CastShadows = false;
	}

	static readonly Dictionary<string, Model> Marks = new();
	static readonly Queue<GameObject> Marked = new();
	const int MaxMarks = 64;

	/// <summary>The mark a weapon leaves on a wall, gone after ten seconds.</summary>
	public static void Mark( string game, Q3Weapon weapon, Vector3 at, Vector3 normal )
	{
		var (name, size, blend) = weapon.Class switch
		{
			"weapon_machinegun" or "weapon_shotgun" => ("gfx/damage/bullet_mrk", 8f, false),
			"weapon_lightning" => ("gfx/damage/hole_lg_mrk", 16f, false),
			"weapon_railgun" => ("gfx/damage/plasma_mrk", 24f, true),
			"weapon_plasmagun" => ("gfx/damage/plasma_mrk", 16f, true),
			"weapon_gauntlet" => (null, 0f, false),
			_ => ("gfx/damage/burn_med_mrk", 64f, false)
		};
		if ( name is null || GameData.Find( game ) is not { } data || Picture( data, name ) is not { } picture ) return;

		var key = $"{data.Dir}/{name}";
		if ( !Marks.TryGetValue( key, out var model ) || model.IsError )
			Marks[key] = model = Quad( MarkMaterial( key, picture, blend ) );

		var go = Make( "mark", at + normal * 0.3f, 10 );
		go.WorldRotation = Rotation.LookAt( normal ) * Rotation.FromRoll( Sandbox.Game.Random.Float( 0, 360 ) );
		go.WorldScale = size;
		go.AddComponent<ModelRenderer>().Model = model;

		Marked.Enqueue( go );
		while ( Marked.Count > MaxMarks )
		{
			var oldest = Marked.Dequeue();
			if ( oldest.IsValid() ) oldest.Destroy();
		}
	}

	/// <summary>Most marks darken the wall by their colour; the energy ones are laid over it.</summary>
	static Material MarkMaterial( string key, Texture picture, bool blend )
	{
		var material = Material.Create( $"q3mark_{key}", MaterialBuilder.ShaderPath );
		var mode = blend ? 1 : 3;
		material.SetFeature( "F_ID3_BLEND", mode );
		material.SetFeature( "F_ID3_SURFACE", 1 );
		material.SetFeature( "F_RENDER_BACKFACES", 1 );
		material.Set( "g_nId3Blend", mode );
		material.Set( "g_flId3StageCount", 1f );
		material.Set( "g_vId3Params", new Vector4( 0, 128, blend ? 0 : 2, 1 ) );
		material.Set( "Stage0", picture );
		var (source, target) = blend
			? (Formats.BlendFactor.SrcAlpha, Formats.BlendFactor.OneMinusSrcAlpha)
			: (Formats.BlendFactor.Zero, Formats.BlendFactor.OneMinusSrcColor);
		material.Set( "g_vS0Blend", new Vector4( (float)source, (float)target, 0, 1 ) );
		material.Set( "g_vS0Gen", new Vector4( 0, 1, 1, 1 ) );
		return material;
	}

	/// <summary>A square one unit across, facing forward.</summary>
	static Model Quad( Material material )
	{
		Vertex Corner( float y, float z ) => new( new Vector3( 0, y, z ), Vector3.Forward, Vector3.Right, new Vector4( y + 0.5f, 0.5f - z, 0, 0 ) );
		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( 4, new List<Vertex> { Corner( -0.5f, -0.5f ), Corner( 0.5f, -0.5f ), Corner( 0.5f, 0.5f ), Corner( -0.5f, 0.5f ) } );
		mesh.CreateIndexBuffer( 6, new List<int> { 0, 1, 2, 0, 2, 3 } );
		mesh.Bounds = new BBox( new Vector3( -0.1f, -0.5f, -0.5f ), new Vector3( 0.1f, 0.5f, 0.5f ) );
		return Model.Builder.AddMesh( mesh ).Create();
	}

	static readonly string[] GibParts = ["abdomen", "arm", "brain", "chest", "fist", "foot", "forearm", "intestine", "leg", "skull"];

	/// <summary>A body blown to pieces.</summary>
	public static void Gibs( string game, Vector3 at )
	{
		if ( GameData.Find( game ) is not { } data ) return;
		foreach ( var part in GibParts )
		{
			var model = Model.Load( data.ResourcePath( $"models/gibs/{part}.md3", ".vmdl" ) );
			if ( model is null || model.IsError ) continue;

			var go = Make( "gib", at + Vector3.Random * 12, 6 );
			go.AddComponent<ModelRenderer>().Model = model;
			go.AddComponent<Q3Gib>().Velocity = Vector3.Random.WithZ( 0 ) * 220 + Vector3.Up * Sandbox.Game.Random.Float( 150, 420 );
		}
		if ( data.PositionalSound( "sound/player/gibsplt1.wav" ) is { } sound ) Sandbox.Sound.Play( sound, at );
	}

	/// <summary>The animation of a missile going off.</summary>
	public static void Explosion( string game, Q3Weapon weapon, Vector3 at )
	{
		var (pattern, size, colour) = weapon.Class switch
		{
			"weapon_rocketlauncher" => ("models/weaphits/rlboom/rlboom_", 96f, new Color( 1, 0.7f, 0.2f )),
			"weapon_grenadelauncher" => ("models/weaphits/glboom/glboom_", 96f, new Color( 1, 0.7f, 0.2f )),
			"weapon_bfg" => ("models/weaphits/bfgboom/bfgboom_", 128f, new Color( 0.3f, 1, 0.3f )),
			_ => (null, 24f, new Color( 0.3f, 0.3f, 1 ))
		};
		Light( at, colour * 3, size * 2.5f, 0.3f );

		if ( GameData.Find( game ) is not { } data ) return;
		var frames = new List<Texture>();
		if ( pattern is null ) frames.Add( Picture( data, "models/weaphits/plasmaboom" ) );
		else
		{
			for ( int i = 1; i <= 8 && data.FindImage( pattern + i ) is not null; i++ )
				frames.Add( Picture( data, pattern + i ) );
		}
		frames.RemoveAll( f => f is null );
		if ( frames.Count == 0 ) return;

		var go = Make( "explosion", at, pattern is null ? 0.2f : 0.5f );
		var sprite = go.AddComponent<SpriteRenderer>();
		sprite.Sprite = Sandbox.Sprite.FromTexture( frames[0] );
		sprite.Size = size;
		sprite.Additive = true;
		sprite.Lighting = false;
		go.GetComponent<Q3Effect>().Frames = frames.Select( f => Sandbox.Sprite.FromTexture( f ) ).ToArray();
	}
}

/// <summary>A piece thrown from a body: flies, falls and comes to rest.</summary>
[Title( "idTech3 Gib" ), Category( "idTech3" ), Icon( "scatter_plot" )]
public sealed class Q3Gib : Component
{
	public Vector3 Velocity { get; set; }

	protected override void OnFixedUpdate()
	{
		if ( Velocity == Vector3.Zero ) return;
		Velocity += Vector3.Down * 800 * Time.Delta;
		var next = WorldPosition + Velocity * Time.Delta;
		var hit = Scene.Trace.Ray( WorldPosition, next ).WithoutTags( "npc", "trigger", "missile", "player" ).Run();
		if ( hit.Hit )
		{
			Velocity = Vector3.Reflect( Velocity, hit.Normal ) * 0.4f;
			if ( Velocity.Length < 60 && hit.Normal.z > 0.7f ) Velocity = Vector3.Zero;
			next = hit.HitPosition + hit.Normal * 2;
		}
		WorldPosition = next;
		WorldRotation *= Rotation.From( 400 * Time.Delta, 250 * Time.Delta, 0 );
	}
}
