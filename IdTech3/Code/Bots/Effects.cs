using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>Removes its object after a while, playing its pictures on the way.</summary>
[Title( "idTech3 Effect" ), Category( "idTech3" ), Icon( "flare" )]
public sealed class Q3Effect : Component
{
	public float Life { get; set; } = 0.5f;
	public Sprite[] Frames { get; set; }
	/// <summary>Units a second a sprite grows by.</summary>
	public float Grow { get; set; }
	/// <summary>Opacity at the start; it fades to nothing over the life. 0 leaves it alone.</summary>
	public float Fade { get; set; }
	public Vector3 Drift { get; set; }

	/// <summary>Texture scroll of a beam, in repeats a second, as a shader's tcMod scroll.</summary>
	public float Scroll { get; set; }
	/// <summary>A beam's brightness wave as a shader's rgbGen wave sin: base, amplitude, frequency. Zero amplitude leaves it alone.</summary>
	public Vector3 Flicker { get; set; }

	TimeSince _age;
	SpriteRenderer _sprite;
	LineRenderer _line;
	Color _lineColour;
	float _size;

	protected override void OnStart()
	{
		_age = 0;
		_sprite = GetComponent<SpriteRenderer>();
		if ( _sprite.IsValid() ) _size = _sprite.Size.x;
		_line = GetComponent<LineRenderer>();
		if ( _line.IsValid() ) _lineColour = _line.Color.Evaluate( 0 );
	}

	protected override void OnUpdate()
	{
		if ( _sprite.IsValid() )
		{
			if ( Frames is { Length: > 0 } ) _sprite.Sprite = Frames[Math.Min( Frames.Length - 1, (int)(_age / Life * Frames.Length) )];
			if ( Grow != 0 ) _sprite.Size = _size + Grow * _age;
			if ( Fade > 0 ) _sprite.Color = _sprite.Color.WithAlpha( Fade * MathF.Max( 0, 1 - _age / Life ) );
		}
		if ( _line.IsValid() && (Fade > 0 || Flicker.y != 0 || Scroll != 0) )
		{
			float bright = Flicker.y != 0 ? MathF.Max( 0, Flicker.x + Flicker.y * MathF.Sin( RealTime.Now * Flicker.z * MathF.PI * 2 ) ) : 1;
			if ( Fade > 0 ) bright *= Fade * MathF.Max( 0, 1 - _age / Life );
			// additive beams fade by colour, as the game's GL_ONE GL_ONE blend does
			_line.Color = new Color( _lineColour.r * bright, _lineColour.g * bright, _lineColour.b * bright, _lineColour.a );
			if ( Scroll != 0 ) _line.Texturing = _line.Texturing with { Offset = RealTime.Now * Scroll };
		}
		if ( Drift != default ) WorldPosition += Drift * Time.Delta;
		if ( _age >= Life ) GameObject.Destroy();
	}
}

/// <summary>Beams, flashes and explosions, using the game's own pictures.</summary>
public static class Effects
{
	static readonly Dictionary<string, Texture> Pictures = new();

	/// <summary>A game picture as a texture, made once. The mounted .vtex loads too late for a short effect.</summary>
	internal static Texture Picture( GameData data, string name, bool glow = false, bool turned = false )
	{
		if ( data.FindImage( name ) is not { } path ) return null;
		var key = $"{data.Dir}/{path}{(glow ? "#glow" : "")}{(turned ? "#turned" : "")}";
		if ( !Pictures.TryGetValue( key, out var texture ) || !texture.IsValid() )
		{
			// decoded up front: a streamed texture arrives after a short effect is over
			var image = data.LoadImage( path )?.ToRgba();
			if ( image is null ) return null;
			// black is clear: the game adds the picture to what is behind it
			if ( glow ) for ( int i = 0; i + 3 < image.Pixels.Length; i += 4 ) image.Pixels[i + 3] = Math.Max( image.Pixels[i], Math.Max( image.Pixels[i + 1], image.Pixels[i + 2] ) );
			if ( turned ) image = Turn( image );
			// sprites and marks: the game clamps these pictures (clampmap); the outermost pixels made clear so a sprite's
			// edge never shows as a faint square (smoke and blood puffs did)
			else ClearEdge( image );
			// explosions are drawn on a round dish model in the game (dishFlashModel), never as a square: fade the
			// picture out towards a circle so the corners of our flat sprite never show
			if ( name.Contains( "boom" ) ) Round( image );
			Pictures[key] = texture = Texture.Create( image.Width, image.Height ).WithData( image.Pixels ).WithMips().Finish();
		}
		return texture;
	}

	/// <summary>
	/// The picture turned a quarter: the game lays a beam picture's width along the beam, a line renderer lays its height
	/// along it (an unturned rail core showed as bars across the beam).
	/// </summary>
	static void Round( IdTech3.Formats.ImageData image )
	{
		int w = image.Width, h = image.Height;
		var p = image.Pixels;
		for ( int y = 0; y < h; y++ )
			for ( int x = 0; x < w; x++ )
			{
				float dx = (x + 0.5f) / w * 2 - 1, dy = (y + 0.5f) / h * 2 - 1;
				float k = Math.Clamp( (1 - MathF.Sqrt( dx * dx + dy * dy )) / 0.3f, 0, 1 );
				int i = (y * w + x) * 4;
				for ( int c = 0; c < 4; c++ ) p[i + c] = (byte)(p[i + c] * k);
			}
	}

	static void ClearEdge( IdTech3.Formats.ImageData image )
	{
		int w = image.Width, h = image.Height;
		var p = image.Pixels;
		// colour too, not just alpha: an added (glow) picture ignores alpha, and the explosion kept its square edge
		void Clear( int i ) { p[i] = p[i + 1] = p[i + 2] = p[i + 3] = 0; }
		for ( int x = 0; x < w; x++ ) { Clear( x * 4 ); Clear( ((h - 1) * w + x) * 4 ); }
		for ( int y = 0; y < h; y++ ) { Clear( (y * w) * 4 ); Clear( (y * w + w - 1) * 4 ); }
	}

	static IdTech3.Formats.ImageData Turn( IdTech3.Formats.ImageData image )
	{
		int w = image.Width, h = image.Height;
		var from = image.Pixels;
		var to = new byte[from.Length];
		for ( int y = 0; y < h; y++ )
			for ( int x = 0; x < w; x++ )
				Array.Copy( from, (y * w + x) * 4, to, (x * h + y) * 4, 4 );
		return new IdTech3.Formats.ImageData { Width = h, Height = w, Mips = { to }, HasAlpha = image.HasAlpha };
	}

	internal static GameObject Make( string name, Vector3 at, float life )
	{
		var go = new GameObject( true, name ) { WorldPosition = at, Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
		go.Tags.Add( "missile" );
		go.AddComponent<Q3Effect>().Life = life;
		return go;
	}

	static readonly Dictionary<Texture, Sprite> Sprites = new();

	/// <summary>One sprite for each picture, so a burst of effects does not make one apiece.</summary>
	internal static Sprite SpriteOf( Texture texture )
	{
		if ( !Sprites.TryGetValue( texture, out var sprite ) || sprite is null ) Sprites[texture] = sprite = Sandbox.Sprite.FromTexture( texture );
		return sprite;
	}

	static readonly Dictionary<(string, string), SoundEvent> Sounds = new();

	/// <summary>A sound of the game at a place, looked up once.</summary>
	/// <summary>Play a sound of the game at the loudness the player chose.</summary>
	internal static SoundHandle Emit( SoundEvent sound, Vector3 at )
	{
		sound.Volume = Q3Settings.Volume;
		return Sandbox.Sound.Play( sound, at );
	}

	/// <summary>A sound that moves with what made it (a weapon's report stays with the shooter, as an entity sound in the game).</summary>
	internal static SoundHandle Play( string game, string path, GameObject follow, bool loop = false )
	{
		var handle = Play( game, path, follow.WorldPosition, loop );
		if ( handle is not null && follow.IsValid() )
		{
			handle.Parent = follow;
			handle.FollowParent = true;
		}
		return handle;
	}

	internal static SoundHandle Play( string game, string path, Vector3 at, bool loop = false )
	{
		if ( path is null ) return null;
		var key = loop ? path + ".loop" : path;
		if ( !Sounds.TryGetValue( (game, key), out var sound ) || !sound.IsValid() )
			Sounds[(game, key)] = sound = GameData.Find( game )?.PositionalSound( path, loop );
		return sound is null ? null : Emit( sound, at );
	}

	public static void Light( Vector3 at, Color colour, float radius, float life )
	{
		var light = Make( "flash", at, life ).AddComponent<PointLight>();
		light.LightColor = colour;
		light.Radius = U( radius );
		light.Shadows = false;
	}

	/// <summary>A picture laid along the beam, scrolling like the game's lightning shader.</summary>
	public static LineRenderer Beam( string game, string picture, Vector3 from, Vector3 to, Color colour, float width, float life, float repeat = 4 )
	{
		width = U( width );
		var line = Make( "beam", from, life ).AddComponent<LineRenderer>();
		line.UseVectorPoints = true;
		line.VectorPoints = [from, to];
		line.Color = colour;
		line.Width = width;
		line.Additive = true;
		line.Lighting = false;
		line.CastShadows = false;
		if ( GameData.Find( game ) is { } data && Picture( data, picture, true, true ) is { } texture )
		{
			line.Opaque = false;
			line.Texturing = line.Texturing with { Texture = texture, UnitsPerTexture = width * repeat, Scroll = 0 };
		}
		return line;
	}

	public static void Beam( Vector3 from, Vector3 to, Color colour, float width, float life )
	{
		width = U( width );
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
		if ( !Q3Settings.Marks || name is null || GameData.Find( game ) is not { } data ) return;
		// the dark marks darken the wall by their colour (GL_ZERO GL_ONE_MINUS_SRC_COLOR): drawn as black whose
		// opacity is the picture's brightness, laid over the wall (the subtractive blend drew them white)
		var picture = blend ? Picture( data, name ) : DarkPicture( data, name );
		if ( picture is null ) return;

		var key = $"{data.Dir}/{name}";
		if ( !Marks.TryGetValue( key, out var model ) || model.IsError )
			Marks[key] = model = Quad( MarkMaterial( key, picture, true ) );

		var go = Make( "mark", at + normal * 0.3f, 10 );
		go.WorldRotation = Rotation.LookAt( normal ) * Rotation.FromRoll( Sandbox.Game.Random.Float( 0, 360 ) );
		go.WorldScale = U( size );
		go.AddComponent<ModelRenderer>().Model = model;

		Marked.Enqueue( go );
		while ( Marked.Count > MaxMarks )
		{
			var oldest = Marked.Dequeue();
			if ( oldest.IsValid() ) oldest.Destroy();
		}
	}

	static readonly Dictionary<string, Texture> Darks = new();

	/// <summary>A picture as black, as opaque as it is bright, its border clear.</summary>
	static Texture DarkPicture( GameData data, string name )
	{
		var key = $"{data.Dir}/{name}";
		if ( Darks.TryGetValue( key, out var texture ) && texture.IsValid() ) return texture;
		if ( data.FindImage( name ) is not { } path || data.LoadImage( path )?.ToRgba() is not { } image ) return null;
		var p = image.Pixels;
		for ( int i = 0; i + 3 < p.Length; i += 4 )
		{
			p[i + 3] = Math.Max( p[i], Math.Max( p[i + 1], p[i + 2] ) );
			p[i] = p[i + 1] = p[i + 2] = 0;
		}
		ClearEdge( image );
		return Darks[key] = Texture.Create( image.Width, image.Height ).WithData( p ).WithMips().Finish();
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

			// LE_FRAGMENT: five to eight seconds, the last one spent sinking into the floor
			var go = Make( "gib", at + Vector3.Random * U( 12 ), 5 + Sandbox.Game.Random.Float( 0, 3 ) );
			go.AddComponent<ModelRenderer>().Model = model;
			var gib = go.AddComponent<Q3Gib>();
			gib.Velocity = U( Vector3.Random.WithZ( 0 ) * 220 + Vector3.Up * Sandbox.Game.Random.Float( 150, 420 ) );
			gib.Game = game;
		}
		// the burst of blood where the body was (CG_GibPlayer starts with a blood explosion)
		for ( int i = 0; i < 4; i++ ) Blood( game, at + Vector3.Random * U( 16 ), 32 );
		if ( data.PositionalSound( "sound/player/gibsplt1.wav" ) is { } sound ) Emit( sound, at );
	}

	/// <summary>The game's blood explosion (CG_Bleed): a short red sprite animation, blood201 to blood205.</summary>
	public static void Blood( string game, Vector3 at, float size = 20 )
	{
		if ( !Q3Settings.Gibs || GameData.Find( game ) is not { } data ) return;
		var frames = new List<Texture>();
		for ( int i = 1; i <= 5; i++ ) if ( Picture( data, $"models/weaphits/blood20{i}" ) is { } f ) frames.Add( f );
		if ( frames.Count == 0 ) return;
		var go = Make( "blood", at, 0.5f );
		var sprite = go.AddComponent<SpriteRenderer>();
		sprite.Sprite = SpriteOf( frames[0] );
		sprite.Size = U( size );
		sprite.Lighting = false;
		go.GetComponent<Q3Effect>().Frames = frames.Select( SpriteOf ).ToArray();
	}

	/// <summary>A puff of the trail a flying gib leaves (bloodTrail, gfx/damage/blood_spurt), drifting down and fading.</summary>
	public static void BloodTrail( string game, Vector3 at )
	{
		if ( GameData.Find( game ) is not { } data || Picture( data, "gfx/damage/blood_spurt" ) is not { } picture ) return;
		var go = Make( "blood trail", at, 2f );
		var sprite = go.AddComponent<SpriteRenderer>();
		sprite.Sprite = SpriteOf( picture );
		sprite.Size = U( 8 );
		sprite.Lighting = false;
		go.GetComponent<Q3Effect>().Fade = 1;
	}

	/// <summary>A blood stain where a gib lands (bloodMark, gfx/damage/blood_stain).</summary>
	public static void BloodMark( string game, Vector3 at, Vector3 normal )
	{
		if ( !Q3Settings.Marks || GameData.Find( game ) is not { } data || Picture( data, "gfx/damage/blood_stain" ) is not { } picture ) return;
		var key = $"{data.Dir}/gfx/damage/blood_stain";
		if ( !Marks.TryGetValue( key, out var model ) || model.IsError )
			Marks[key] = model = Quad( MarkMaterial( key, picture, true ) ); // bloodMark is alpha-blended (GL_SRC_ALPHA)
		var go = Make( "mark", at + normal * 0.3f, 10 );
		go.WorldRotation = Rotation.LookAt( normal ) * Rotation.FromRoll( Sandbox.Game.Random.Float( 0, 360 ) );
		go.WorldScale = U( Sandbox.Game.Random.Float( 16, 24 ) );
		go.AddComponent<ModelRenderer>().Model = model;
		Marked.Enqueue( go );
	}

	/// <summary>
	/// A body appearing at a spawn point (EV_PLAYER_TELEPORT_IN): the teleport sound and the game's spawn effect, the
	/// models/misc/telep model drawn for half a second.
	/// </summary>
	public static void TeleportIn( string game, Vector3 feet )
	{
		if ( GameData.Find( game ) is not { } data ) return;
		Play( game, "sound/world/telein.wav", feet );
		// CG_SpawnEffect: telep.md3 drawn with teleportEffect (teleportEffect2 added, GL_ONE GL_ONE), fading out over
		// half a second, 16 below the player origin. Its own surface material drew it as an opaque orange column
		var go = Make( "teleport", feet + Vector3.Up * U( 8 ), 0.5f );
		Light( feet + Vector3.Up * U( 32 ), new Color( 1f, 0.6f, 0.55f ) * 2, 160, 0.4f );
		var model = Model.Load( data.ResourcePath( "models/misc/telep.md3", ".vmdl" ) );
		if ( model is null || model.IsError || Picture( data, "gfx/misc/teleportEffect2", true ) is not { } picture ) return;
		// (the converted teleportEffect shader drew nothing: rgbGen entity has no colour here)
		// drawn as the marks are (the path that shows), as opaque as the picture is bright: the added material drew nothing
		// built each time: a material made before a scene load drew nothing after it
		var material = AddMaterial( "teleport", Clear( data, "gfx/misc/teleportEffect2" ) ?? picture );
		var renderer = go.AddComponent<ModelRenderer>();
		renderer.Model = model;
		renderer.MaterialOverride = material;
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		go.AddComponent<Q3FadeModel>().Life = 0.5f;
	}


	/// <summary>The picture with every alpha cleared: drawn premultiplied, that adds it to what is behind (GL_ONE GL_ONE).</summary>
	static Texture Clear( GameData data, string name )
	{
		if ( data.FindImage( name ) is not { } path || data.LoadImage( path )?.ToRgba() is not { } image ) return null;
		for ( int i = 3; i < image.Pixels.Length; i += 4 ) image.Pixels[i] = 0;
		// tcMod scale 1 4: the flare repeats four times up the column, the rings the game shows
		var tiled = new byte[image.Pixels.Length * 4];
		for ( int k = 0; k < 4; k++ ) Array.Copy( image.Pixels, 0, tiled, k * image.Pixels.Length, image.Pixels.Length );
		return Texture.Create( image.Width, image.Height * 4 ).WithData( tiled ).WithMips().Finish();
	}

	/// <summary>
	/// An added material that draws: premultiplied blend (mode 4) over a picture with no alpha is GL_ONE GL_ONE.
	/// (The additive mode built at run time drew nothing.) Fade it with Tint's colour, never its alpha.
	/// </summary>
	static Material AddMaterial( string key, Texture picture )
	{
		var material = Material.Create( $"q3plus_{key}", MaterialBuilder.ShaderPath );
		material.SetFeature( "F_ID3_BLEND", 4 );
		material.SetFeature( "F_ID3_SURFACE", 1 );
		material.SetFeature( "F_RENDER_BACKFACES", 1 );
		material.Set( "g_nId3Blend", 4 );
		material.Set( "g_flId3StageCount", 1f );
		material.Set( "g_vId3Params", new Vector4( 0, 128, 0, 1 ) );
		material.Set( "Stage0", picture );
		material.Set( "g_vS0Blend", new Vector4( (float)Formats.BlendFactor.One, (float)Formats.BlendFactor.One, 0, 1 ) );
		material.Set( "g_vS0Gen", new Vector4( 0, 1, 1, 1 ) );
		return material;
	}

	/// <summary>A picture added to what is behind it (GL_ONE GL_ONE), both sides drawn.</summary>
	static Material AddedMaterial( string key, Texture picture )
	{
		var material = Material.Create( $"q3add_{key}", MaterialBuilder.ShaderPath );
		material.SetFeature( "F_ID3_BLEND", 1 );
		material.SetFeature( "F_ID3_SURFACE", 1 );
		material.SetFeature( "F_RENDER_BACKFACES", 1 );
		material.Set( "g_nId3Blend", 1 );
		material.Set( "g_flId3StageCount", 1f );
		material.Set( "g_vId3Params", new Vector4( 0, 128, 0, 1 ) );
		material.Set( "Stage0", picture );
		material.Set( "g_vS0Blend", new Vector4( (float)Formats.BlendFactor.One, (float)Formats.BlendFactor.One, 0, 1 ) );
		material.Set( "g_vS0Gen", new Vector4( 0, 1, 1, 1 ) );
		return material;
	}

	/// <summary>The animation of a missile going off.</summary>
	public static void Explosion( string game, Q3Weapon weapon, Vector3 at, Vector3 normal = default )
	{
		var (pattern, size, colour) = weapon.Class switch
		{
			"weapon_rocketlauncher" => ("models/weaphits/rlboom/rlboom_", 144f, new Color( 1, 0.7f, 0.2f )),
			"weapon_grenadelauncher" => ("models/weaphits/glboom/glboom_", 144f, new Color( 1, 0.7f, 0.2f )),
			"weapon_bfg" => ("models/weaphits/bfgboom/bfgboom_", 128f, new Color( 0.3f, 1, 0.3f )),
			_ => (null, 24f, new Color( 0.3f, 0.3f, 1 ))
		};
		// out from the wall: a light in the wall's plane only grazes it (the game's dlight lit the wall round the hit)
		var lit = normal.LengthSquared > 0.5f ? at + normal * U( 24 ) : at;
		Light( lit, colour * 12, size * 8f, 0.4f );
		if ( weapon.Class is "weapon_rocketlauncher" or "weapon_grenadelauncher" )
		{
			for ( int i = 0; i < 5; i++ )
				WeaponFx.Smoke( game, at + Vector3.Random * U( 16 ), 20, 30, 1f, 0.3f, Vector3.Random.WithZ( 0 ) * 30 + Vector3.Up * 40 );
		}

		if ( GameData.Find( game ) is not { } data ) return;
		var frames = new List<Texture>();
		if ( pattern is null ) frames.Add( Picture( data, "models/weaphits/plasmaboom", true ) );
		else
		{
			for ( int i = 1; i <= 8 && data.FindImage( pattern + i ) is not null; i++ )
				frames.Add( Picture( data, pattern + i, true ) );
		}
		frames.RemoveAll( f => f is null );
		if ( frames.Count == 0 ) return;

		var go = Make( "explosion", normal.LengthSquared > 0.5f ? at + normal * U( 12 ) : at, pattern is null ? 0.2f : 0.5f );
		var sprite = go.AddComponent<SpriteRenderer>();
		sprite.Sprite = SpriteOf( frames[0] );
		sprite.Size = U( size );
		sprite.Additive = true;
		sprite.Lighting = false;
		go.GetComponent<Q3Effect>().Frames = frames.Select( SpriteOf ).ToArray();
	}
}

/// <summary>A piece thrown from a body: flies, falls and comes to rest.</summary>
[Title( "idTech3 Gib" ), Category( "idTech3" ), Icon( "scatter_plot" )]
public sealed class Q3Gib : Component
{
	public Vector3 Velocity { get; set; }
	public string Game { get; set; }
	TimeUntil _nextTrail;
	int _marks;
	TimeSince _age;
	float _sunk;

	protected override void OnStart() => _age = 0;

	/// <summary>CG_AddFragment: in its last second (SINK_TIME) a gib sinks 16 units into the ground before it goes.</summary>
	protected override void OnUpdate()
	{
		if ( GetComponent<Q3Effect>() is not { } fx ) return;
		float left = fx.Life - _age;
		if ( left >= 1 ) return;
		float sink = (1 - MathF.Max( 0, left )) * U( 16 );
		WorldPosition -= Vector3.Up * (sink - _sunk);
		_sunk = sink;
	}

	protected override void OnFixedUpdate()
	{
		if ( Velocity == Vector3.Zero ) return;
		Velocity += Vector3.Down * Q3Scale.Gravity * Time.Delta;
		var next = WorldPosition + Velocity * Time.Delta;
		var hit = Scene.Trace.Ray( WorldPosition, next ).WithoutTags( "npc", "trigger", "missile", "player" ).Run();
		// a trail of blood while it flies (LEF_PUFF_DONT_SCALE bloodTrail every 50 ms) and a stain where it hits
		if ( Game is not null && _nextTrail && Velocity.Length > U( 60 ) )
		{
			_nextTrail = 0.05f;
			Effects.BloodTrail( Game, WorldPosition );
		}
		if ( hit.Hit )
		{
			if ( Game is not null && _marks++ < 2 ) Effects.BloodMark( Game, hit.HitPosition, hit.Normal );
			Velocity = Vector3.Reflect( Velocity, hit.Normal ) * 0.4f;
			if ( Velocity.Length < U( 60 ) && hit.Normal.z > 0.7f ) Velocity = Vector3.Zero;
			next = hit.HitPosition + hit.Normal * U( 2 );
		}
		WorldPosition = next;
		WorldRotation *= Rotation.From( 400 * Time.Delta, 250 * Time.Delta, 0 );
	}
}

/// <summary>A model that fades to nothing over its life (rgbGen entity with a falling colour).</summary>
[Title( "idTech3 Fading Model" ), Category( "idTech3" ), Icon( "blur_on" )]
public sealed class Q3FadeModel : Component
{
	public float Life { get; set; } = 0.5f;
	TimeSince _age;

	protected override void OnStart() => _age = 0;

	protected override void OnUpdate()
	{
		if ( GetComponent<ModelRenderer>() is { } r ) { float f = MathF.Max( 0, 1 - _age / Life ); r.Tint = new Color( f, f, f, 1 ); }
	}
}
