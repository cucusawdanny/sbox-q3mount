using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>What a Quake III weapon looks and sounds like beyond its damage: flashes, smoke, sparks, shells, rings.</summary>
public static class WeaponFx
{
	/// <summary>The colour of the light a weapon throws when it fires, as in the game.</summary>
	public static Color FlashColour( Q3Weapon weapon ) => weapon.Class switch
	{
		"weapon_machinegun" or "weapon_shotgun" => new Color( 1, 1, 0 ),
		"weapon_rocketlauncher" => new Color( 1, 0.75f, 0 ),
		"weapon_grenadelauncher" => new Color( 1, 0.7f, 0 ),
		"weapon_plasmagun" or "weapon_lightning" => new Color( 0.6f, 0.6f, 1 ),
		"weapon_railgun" => new Color( 1, 0.5f, 0 ),
		"weapon_bfg" => new Color( 1, 0.7f, 1 ),
		_ => new Color( 1, 0.75f, 0.4f )
	};

	/// <summary>A puff of smoke that grows, drifts and fades.</summary>
	public static void Smoke( string game, Vector3 at, float size, float grow, float life, float alpha, Vector3 drift )
	{
		if ( GameData.Find( game ) is not { } data || Effects.Picture( data, "gfx/misc/smokepuff3" ) is not { } picture ) return;
		var go = Effects.Make( "smoke", at, life );
		var sprite = go.AddComponent<SpriteRenderer>();
		sprite.Sprite = Effects.SpriteOf( picture );
		sprite.Size = U( size );
		sprite.Color = new Color( 0.75f, 0.75f, 0.75f, alpha );
		sprite.Lighting = false;
		sprite.Shadows = false;
		var effect = go.GetComponent<Q3Effect>();
		effect.Grow = U( grow );
		effect.Fade = alpha;
		effect.Drift = U( drift );
	}

	/// <summary>A flash of additive light on a picture, optionally turning through its animation.</summary>
	public static void Glow( string game, string picture, Vector3 at, float size, float life, params string[] frames )
	{
		if ( GameData.Find( game ) is not { } data ) return;
		var names = frames.Length > 0 ? frames : [picture];
		var sprites = names.Select( n => Effects.Picture( data, n, true ) ).Where( t => t is not null ).Select( Effects.SpriteOf ).ToArray();
		if ( sprites.Length == 0 ) return;

		var go = Effects.Make( "glow", at, life );
		var sprite = go.AddComponent<SpriteRenderer>();
		sprite.Sprite = sprites[0];
		sprite.Size = U( size );
		sprite.Additive = true;
		sprite.Lighting = false;
		sprite.Shadows = false;
		var effect = go.GetComponent<Q3Effect>();
		effect.Frames = sprites;
		effect.Fade = 1;
	}

	static readonly string[] Ricochets = ["sound/weapons/machinegun/ric1.wav", "sound/weapons/machinegun/ric2.wav", "sound/weapons/machinegun/ric3.wav"];
	static readonly string[] Zaps = ["sound/weapons/lightning/lg_hit.wav", "sound/weapons/lightning/lg_hit2.wav", "sound/weapons/lightning/lg_hit3.wav"];

	/// <summary>What a shot leaves where it lands: a spark, a puff, a ring, a crackle and the sound of it.</summary>
	public static void Impact( string game, Q3Weapon weapon, Vector3 at, Vector3 normal, bool loud )
	{
		var spot = at + normal * U( 2 );
		switch ( weapon.Class )
		{
			case "weapon_machinegun" or "weapon_shotgun":
				Glow( game, null, spot, 10, 0.15f, "models/weaphits/bullet1", "models/weaphits/bullet2", "models/weaphits/bullet3" );
				if ( loud ) Smoke( game, spot, 6, 18, 0.5f, 0.3f, normal * 30 + Vector3.Up * 12 );
				if ( loud && Sandbox.Game.Random.Int( 0, 2 ) == 0 ) Effects.Play( game, Sandbox.Game.Random.FromArray( Ricochets ), at );
				break;
			case "weapon_lightning":
				// the impact flare (crackle.md3 in the game): a bright added burst
				Glow( game, "models/weaphits/plasmaboom", spot, 48, 0.12f );
				Effects.Light( spot, new Color( 0.6f, 0.6f, 1 ) * 1.5f, 80, 0.08f );
				if ( loud ) Effects.Play( game, Sandbox.Game.Random.FromArray( Zaps ), at );
				break;
			case "weapon_railgun":
				Glow( game, null, spot, 56, 0.45f, "models/weaphits/ring02_1", "models/weaphits/ring02_2", "models/weaphits/ring02_3", "models/weaphits/ring02_4" );
				Effects.Light( spot, new Color( 1, 0.5f, 0 ) * 2, 160, 0.2f );
				Smoke( game, spot, 12, 30, 0.7f, 0.35f, normal * 20 );
				break;
		}
	}

	/// <summary>The twisting rings that follow a rail shot.</summary>
	public static void RailSpiral( string game, Vector3 from, Vector3 to )
	{
		if ( GameData.Find( game ) is not { } data || Effects.Picture( data, "gfx/misc/raildisc_mono2", true ) is not { } disc ) return;
		var axis = to - from;
		float length = axis.Length;
		if ( length < U( 64 ) ) return;
		axis /= length;
		var side = Vector3.Cross( axis, Vector3.Up ).Normal;
		var up = Vector3.Cross( side, axis );
		var sprite = Effects.SpriteOf( disc );

		float Step = U( 28 );
		int count = Math.Min( 48, (int)(length / Step) );
		for ( int i = 1; i < count; i++ )
		{
			float angle = i * 0.55f;
			var at = from + axis * (i * Step) + (side * MathF.Cos( angle ) + up * MathF.Sin( angle )) * U( 5 );
			var go = Effects.Make( "rail ring", at, 0.9f );
			var renderer = go.AddComponent<SpriteRenderer>();
			renderer.Sprite = sprite;
			renderer.Size = U( 5 );
			renderer.Additive = true;
			renderer.Lighting = false;
			renderer.Shadows = false;
			var effect = go.GetComponent<Q3Effect>();
			effect.Fade = 1;
			effect.Grow = U( 6 );
		}
	}

	/// <summary>A spent casing flung out of the ejection port.</summary>
	public static void Shell( string game, Q3Weapon weapon, Vector3 at, Vector3 right, Vector3 up )
	{
		var name = weapon.Class == "weapon_shotgun" ? "s_shell" : "m_shell";
		if ( GameData.Find( game ) is not { } data || !data.Fs.Exists( $"models/weapons2/shells/{name}.md3" ) ) return;
		var model = Model.Load( data.ResourcePath( $"models/weapons2/shells/{name}.md3", ".vmdl" ) );
		if ( model is null || model.IsError ) return;

		if ( Q3Settings.BrassTime <= 0 ) return;
		var go = Effects.Make( "shell", at, Q3Settings.BrassTime / 1000 );
		go.AddComponent<ModelRenderer>().Model = model;
		go.AddComponent<Q3Gib>().Velocity = U( right * Sandbox.Game.Random.Float( 60, 120 ) + up * Sandbox.Game.Random.Float( 60, 140 ) );
	}
}
