namespace IdTech3;

/// <summary>shooter_rocket, shooter_grenade, shooter_plasma: fires a missile at its target (or along its angles) when used.</summary>
[Title( "idTech3 Shooter" ), Category( "idTech3" ), Icon( "my_location" )]
public sealed class Q3Shooter : Component, IId3Usable
{
	[Property] public string Weapon { get; set; } = "weapon_rocketlauncher";
	[Property] public string Game { get; set; }
	/// <summary>Aimed at this point when set, else along <see cref="Direction"/>.</summary>
	[Property] public Vector3? AimAt { get; set; }
	[Property] public Vector3 Direction { get; set; } = Vector3.Forward;
	/// <summary>InitShooter: sin of the "random" spread angle.</summary>
	[Property] public float Spread { get; set; }

	public void Use( GameObject activator )
	{
		if ( Arsenal.All.FirstOrDefault( w => w.Class == Weapon ) is not { Speed: > 0 } weapon ) return;
		var dir = AimAt is { } at ? (at - WorldPosition).Normal : Direction.Normal;
		// Use_Shooter: a random turn up/right of up to the spread
		var right = Vector3.Cross( dir, Vector3.Up );
		if ( right.LengthSquared < 0.01f ) right = Vector3.Right;
		right = right.Normal;
		var up = Vector3.Cross( right, dir ).Normal;
		dir = (dir + up * Sandbox.Game.Random.Float( -1, 1 ) * Spread + right * Sandbox.Game.Random.Float( -1, 1 ) * Spread).Normal;

		var go = new GameObject( true, "missile" ) { WorldPosition = WorldPosition, WorldRotation = Rotation.LookAt( dir ) };
		go.Tags.Add( "missile" );
		var missile = go.AddComponent<Missile>();
		missile.Weapon = weapon;
		missile.Owner = GameObject;
		missile.Velocity = dir * weapon.Speed;
		missile.Game = Game;
		if ( weapon.Missile is { } path && GameData.Find( Game ) is { } data && data.Fs.Exists( path ) )
			go.AddComponent<ModelRenderer>().Model = Model.Load( data.FileResourcePath( path, ".vmdl" ) );
		missile.Dress();
		Effects.Play( Game, weapon.FireSound, WorldPosition );
	}
}
