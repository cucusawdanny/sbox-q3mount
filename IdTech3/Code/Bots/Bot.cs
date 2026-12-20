using static IdTech3.Q3Scale;
using IdTech3.Formats;

namespace IdTech3;

/// <summary>Added to maps that ship a navigation file, so bots can find it.</summary>
[Title( "idTech3 Bot Map" ), Category( "idTech3" ), Icon( "map" )]
public sealed class BotMap : Component
{
	[Property] public string Game { get; set; }
	[Property] public string NavigationFile { get; set; }

	AasFile _aas;

	public AasFile Navigation => _aas ??= !string.IsNullOrEmpty( NavigationFile ) && GameData.Find( Game ) is { } game
		? AasFile.Load( game.Read( NavigationFile ), game.WorldScale ) : null;

	/// <summary>Use the generated navigation mesh even when the map has an .aas file.</summary>
	[Property] public bool ForceNavMesh { get; set; }

	Task<bool> _mesh;
	NavMeshRouter _meshRouter;

	/// <summary>The router for this map. Null while the navigation mesh is still being generated.</summary>
	public IBotRouter Router()
	{
		if ( !ForceNavMesh && Navigation is { } aas ) return new AasRouter( aas );

		if ( _mesh is null )
		{
			var mesh = Scene.NavMesh;
			mesh.IsEnabled = true;
			mesh.AgentRadius = U( 15 );
			mesh.AgentHeight = U( 56 );
			mesh.AgentStepSize = U( 18 );
			mesh.AgentMaxSlope = 46;
			mesh.GenerateLinks = true;

			// doors open for bots, so they must not cut the mesh in two
			foreach ( var door in Scene.GetAllComponents<Mover>().Where( m => m.Kind != MoverKind.Plat ) ) door.GameObject.Tags.Add( "nav_ignore" );
			mesh.ExcludedBodies.Add( "nav_ignore" );
			mesh.AgentMaxDrop = U( 512 );
			mesh.AgentMaxJumpHeight = U( 48 );
			mesh.AgentMaxJumpDistance = U( 128 );
			_mesh = mesh.Generate( Scene.PhysicsWorld );
		}
		return _mesh.IsCompleted ? _meshRouter ??= new NavMeshRouter( Scene ) : null;
	}
}

/// <summary>
/// A bot that roams between items over the map's own navigation file. Moves by itself
/// (no physics); it does not fight yet, and does not ride platforms.
/// </summary>
[Title( "idTech3 Bot" ), Category( "idTech3" ), Icon( "smart_toy" )]
public sealed partial class Bot : Component, Component.IDamageable
{
	static float Speed => U( 320 );
	/// <summary>A player origin is this far above the feet.</summary>
	public static float OriginHeight => U( 24 );

	[Property] public string Game { get; set; }
	[Property] public string Script { get; set; }
	[Property] public float Health { get; set; } = 125;

	static float SightRange => U( 2000 );

	/// <summary>Difficulty, 1 to 5.</summary>
	[Property, Range( 1, 5 )] public int Skill { get; set; } = 3;

	[Property] public float Armor { get; set; }

	/// <summary>0 for none, <see cref="Q3Match.Red"/> or <see cref="Q3Match.Blue"/>.</summary>
	[Property] public int Team { get; set; }

	public string DisplayName => Text( "CHARACTERISTIC_NAME" ) ?? GameObject.Name;

	Q3Match _match;
	Q3Match Match => _match.IsValid() ? _match : _match = Q3Match.For( Scene );
	TimeSince _spoke;
	TimeUntil _objective;

	/// <summary>Frags this bot has scored.</summary>
	[Property] public int Score { get; set; }

	BotPlanner _planner;
	TimeSince _lastFrag = 100;
	int _rails;

	/// <summary>Rewards called out so far.</summary>
	public int Excellent { get; private set; }
	public int Impressive { get; private set; }

	/// <summary>Two rail hits in a row are impressive.</summary>
	public void RailHit()
	{
		if ( ++_rails % 2 != 0 ) return;
		Impressive++;
		Reward( "impressive" );
	}

	/// <summary>Two frags within three seconds are excellent.</summary>
	public void Fragged()
	{
		if ( _lastFrag < 3 )
		{
			Excellent++;
			Reward( "excellent" );
		}
		_lastFrag = 0;
	}

	public void Reward( string name )
	{
		Match.Say( $"{DisplayName}: {char.ToUpper( name[0] )}{name[1..]}!" );
		Play( $"sound/feedback/{name}.wav", Origin );
	}
	IBotRouter _router;
	Component _enemy;
	TimeUntil _nextShot, _nextLook, _respawn, _reacted, _decay;
	bool _dead;
	Q3Weapon _weapon = Arsenal.Machinegun;
	readonly HashSet<Q3Weapon> _weapons = [Arsenal.Gauntlet, Arsenal.Machinegun];
	readonly Dictionary<string, int> _ammo = new() { ["INVENTORY_BULLETS"] = 100 };
	readonly Dictionary<string, TimeUntil> _powerups = new();
	readonly Dictionary<string, SoundEvent> _sounds = new();
	ItemSpot[] _spots;
	TimeSince _spotsAge;
	BotScript _character, _weaponWeights, _chat;
	List<BotStep> _steps;
	int _step, _goal;
	Vector3 _from;
	float _progress;
	TimeUntil _think;

	/// <summary>The weapon in hand.</summary>
	public string WeaponName => _weapon.Name;

	/// <summary>Hand it a weapon and keep it in hand (for tests and game modes).</summary>
	public void Arm( string className )
	{
		if ( Arsenal.All.FirstOrDefault( w => w.Class == className ) is not { } weapon ) return;
		if ( weapon != Arsenal.Gauntlet ) Pickup( className );
		_weapons.Clear();
		_weapons.Add( weapon );
		_weapon = weapon;
	}

	/// <summary>True if it has picked up this weapon.</summary>
	public bool Has( string className ) => _weapons.Any( w => w.Class == className );

	/// <summary>target_remove_powerups: every powerup it holds is gone.</summary>
	public void RemovePowerups() => _powerups.Clear();

	public bool Powered( string powerup ) => _powerups.TryGetValue( powerup, out var left ) && !left;

	/// <summary>How much of an INVENTORY_ entry of the bot files it holds.</summary>
	int Holding( string inventory )
	{
		switch ( inventory )
		{
			case "INVENTORY_HEALTH": return (int)Health;
			case "INVENTORY_ARMOR": return (int)Armor;
			case "INVENTORY_QUAD": return Powered( "item_quad" ) ? 1 : 0;
			case "INVENTORY_HASTE": return Powered( "item_haste" ) ? 1 : 0;
			case "INVENTORY_REGEN": return Powered( "item_regen" ) ? 1 : 0;
			case "INVENTORY_INVISIBILITY": return Powered( "item_invis" ) ? 1 : 0;
			case "INVENTORY_ENVIRONMENTSUIT": return Powered( "item_enviro" ) ? 1 : 0;
			case "INVENTORY_FLIGHT": return Powered( "item_flight" ) ? 1 : 0;
		}
		if ( _ammo.TryGetValue( inventory, out var count ) ) return count;
		return _weapons.Any( w => w.Inventory == inventory ) ? 1 : 0;
	}

	void Give( Q3Weapon weapon, int amount )
	{
		if ( weapon.AmmoInventory is { } slot ) _ammo[slot] = Math.Min( 200, _ammo.GetValueOrDefault( slot ) + amount );
	}

	/// <summary>Take an item if it is any use now.</summary>
	public bool Pickup( string item )
	{
		if ( Arsenal.All.FirstOrDefault( w => w.Class == item ) is { } weapon )
		{
			_weapons.Add( weapon );
			Give( weapon, weapon.Loaded );
			return true;
		}
		if ( Arsenal.All.FirstOrDefault( w => w.AmmoClass == item ) is { } boxed )
		{
			if ( _ammo.GetValueOrDefault( boxed.AmmoInventory ) >= 200 ) return false;
			Give( boxed, boxed.Box );
			return true;
		}

		switch ( item )
		{
			case "item_health_small": return Heal( 5, 200 );
			case "item_health": return Heal( 25, 100 );
			case "item_health_large": return Heal( 50, 100 );
			case "item_health_mega": return Heal( 100, 200 );
			case "item_armor_shard": return Plate( 5 );
			case "item_armor_combat": return Plate( 50 );
			case "item_armor_body": return Plate( 100 );
			case "item_quad" or "item_haste" or "item_regen" or "item_invis" or "item_enviro" or "item_flight":
				_powerups[item] = item == "item_flight" ? 60 : 30;
				return true;
			default: return false;
		}
	}

	bool Heal( float amount, float limit )
	{
		if ( Health >= limit ) return false;
		Health = MathF.Min( limit, Health + amount );
		return true;
	}

	bool Plate( float amount )
	{
		if ( Armor >= 200 ) return false;
		Armor = MathF.Min( 200, Armor + amount );
		return true;
	}

	/// <summary>Once a second: regeneration, and health and armor over 100 drain away.</summary>
	void Decay()
	{
		if ( !_decay ) return;
		_decay = 1;
		if ( Powered( "item_regen" ) ) Health = MathF.Min( 200, Health + (Health < 100 ? 15 : 5) );
		else if ( Health > 100 ) Health -= 1;
		if ( Armor > 100 ) Armor -= 1;
	}

	/// <summary>Pick up whatever it is standing on.</summary>
	void Collect()
	{
		// weapons dropped by the dead appear as the match goes on
		if ( _spots is null || _spotsAge > 0.5f )
		{
			_spots = Registry<ItemSpot>.All.Where( s => s.IsValid() && s.Scene == Scene ).ToArray();
			_spotsAge = 0;
		}
		foreach ( var spot in _spots )
		{
			if ( !spot.IsValid() || !spot.Available ) continue;
			var offset = spot.WorldPosition - Origin;
			if ( offset.WithZ( 0 ).LengthSquared > U( 36 ) * U( 36 ) || MathF.Abs( offset.z ) > U( 56 ) ) continue;
			if ( !Pickup( spot.ClassName ) ) continue;
			spot.Take( GameObject );
			Play( ItemSpot.PickupSound( spot.ClassName ), Origin );
		}
	}

	void Play( string path, Vector3 at )
	{
		if ( path is null ) return;
		if ( !_sounds.TryGetValue( path, out var sound ) ) _sounds[path] = sound = GameData.Find( Game )?.PositionalSound( path );
		if ( sound is not null ) Effects.Emit( sound, at );
	}

	Vector3 Origin
	{
		get => WorldPosition + Vector3.Up * OriginHeight;
		set => WorldPosition = value - Vector3.Up * OriginHeight;
	}

	/// <summary>Below this a body bursts, as in the game.</summary>
	internal const float GibHealth = -40;

	void IDamageable.OnDamage( in DamageInfo damage )
	{
		if ( IsProxy ) return;
		if ( _dead )
		{
			// a corpse can still be blown apart
			Health -= damage.Damage;
			if ( Health <= GibHealth ) Gib();
			return;
		}

		// team mates cannot hurt each other
		if ( !Q3Settings.FriendlyFire && Match.Teams && damage.Attacker?.GetComponent<Bot>() is { } friend && friend != this && friend.Team == Team ) return;

		float amount = damage.Damage * Q3Settings.DamageScale;
		if ( Powered( "item_enviro" ) ) amount *= 0.5f;
		// a hit draws blood where it struck (CG_Bleed)
		if ( amount > 0 ) Effects.Blood( Game, damage.Position != Vector3.Zero ? damage.Position : Origin + Vector3.Random * 8 );
		// armor takes two thirds
		float saved = MathF.Min( Armor, amount * 0.66f );
		Armor -= saved;
		Health -= amount - saved;
		if ( Health > 0 )
		{
			Noticed( damage.Attacker );
			if ( _nextPain )
			{
				_nextPain = 0.7f;
				Voice( Health < 25 ? "pain25_1" : Health < 50 ? "pain50_1" : Health < 75 ? "pain75_1" : "pain100_1" );
			}
			return;
		}

		Match.Killed( this, damage.Attacker, damage.Attacker?.GetComponent<Bot>()?.WeaponName );
		if ( _weapon is not null ) ItemSpot.Drop( Game, _weapon.Class, Origin );
		_dead = true;
		_respawn = Q3Settings.Respawn ? Q3Settings.RespawnDelay : Q3Settings.CorpseTime;
		_enemy = null;
		_steps = null;
		Velocity = Vector3.Zero;
		SetSolid( false );
		GetComponent<BotAnimator>()?.Die();
		if ( Health <= GibHealth ) Gib();
		else
		{
			Voice( $"death{Sandbox.Game.Random.Int( 1, 3 )}" );
			// the body stays where it fell, apart from the bot, which comes back at its respawn
			if ( GetComponent<BotAnimator>() is { } animator && GetComponentInChildren<ModelRenderer>() is { } renderer )
			{
				_corpse = Corpse.Leave( animator, renderer, WorldPosition, WorldRotation, Health );
				ShowBody( false );
			}
		}
	}

	GameObject _corpse;
	bool _gibbed;

	void Gib()
	{
		if ( _gibbed ) return;
		_gibbed = true;
		if ( _corpse.IsValid() ) { _corpse.Destroy(); _corpse = null; }
		ShowBody( false );
		if ( Q3Settings.Gibs ) Effects.Gibs( Game, Origin );
	}

	void ShowBody( bool shown )
	{
		foreach ( var renderer in Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
			renderer.Enabled = shown;
	}

	/// <summary>A corpse stays to be seen but cannot be hit.</summary>
	void SetSolid( bool solid )
	{
		foreach ( var child in GameObject.Children.Where( c => c.Name == "Collider" ) )
			child.Enabled = solid;
	}

	/// <summary>One of the character's own sounds, or Sarge's where it has none.</summary>
	public void Voice( string name )
	{
		if ( GameData.Find( Game ) is not { } game || GetComponent<BotAnimator>()?.Folder is not { } folder ) return;
		var path = $"sound/player/{folder[(folder.LastIndexOf( '/' ) + 1)..]}/{name}.wav";
		Play( game.Fs.Exists( path ) ? path : $"sound/player/sarge/{name}.wav", Origin );
	}

	TimeUntil _nextStep, _nextPain;

	void Footsteps()
	{
		if ( !_nextStep || Velocity.WithZ( 0 ).Length < U( 100 ) || MathF.Abs( Velocity.z ) > U( 100 ) ) return;
		_nextStep = 0.34f;
		Play( $"sound/player/footsteps/step{Sandbox.Game.Random.Int( 1, 4 )}.wav", WorldPosition );
	}

	void Respawn()
	{
		_deck = null; _ride = null;
		// the body was hidden when the corpse took its place, or when it burst
		_gibbed = false; _hopZ = 0; _hopSpeed = 0; _fallSpeed = 0;
		ShowBody( true );
		var spawns = Scene.GetAllComponents<SpawnPoint>().ToArray();
		if ( spawns.Length > 0 ) WorldPosition = Sandbox.Game.Random.FromArray( spawns ).WorldPosition;
		Transform.ClearInterpolation();
		Effects.TeleportIn( Game, WorldPosition );
		Telefrag();
		Health = 125;
		Armor = 0;
		_weapons.Clear();
		_weapons.Add( Arsenal.Gauntlet );
		_weapons.Add( Arsenal.Machinegun );
		_weapon = Arsenal.Machinegun;
		_ammo.Clear();
		_ammo["INVENTORY_BULLETS"] = 100;
		if ( Q3Settings.AllWeapons )
		{
			foreach ( var weapon in Arsenal.All.Where( w => !_weapons.Contains( w ) ) ) _weapons.Add( weapon );
			foreach ( var weapon in Arsenal.All.Where( w => w.AmmoInventory is not null ) ) _ammo[weapon.AmmoInventory] = Math.Max( _ammo.GetValueOrDefault( weapon.AmmoInventory ), weapon.Loaded );
		}
		_powerups.Clear();
		_dead = false;
		_planner = null;
		SetSolid( true );
		GetComponent<BotAnimator>()?.Revive();
	}

	static string Folder( Q3Weapon weapon ) => WeaponFolder( weapon.Class );

	/// <summary>Where a weapon's model lives under models/weapons2.</summary>
	public static string WeaponFolder( string className ) => className["weapon_".Length..] switch
	{
		"grenadelauncher" => "grenadel",
		"rocketlauncher" => "rocketl",
		"plasmagun" => "plasma",
		var other => other
	};

	/// <summary>
	/// A number from the bot's character, as the game builds one: the character file's skill 1, 4 and 5 blocks, a value a
	/// block lacks taken from default_c.c at that skill, and skills 2 and 3 blended between skill 1 and 4 (BotLoadCharacter,
	/// BotInterpolateCharacters). The nearest block alone made Xaero's skill 3 shotgun 0.6 and Sarge's 0.8.
	/// </summary>
	float Trait( string name, float fallback )
	{
		float? At( int skill ) => Block( name, skill ) is { } t && float.TryParse( t, System.Globalization.CultureInfo.InvariantCulture, out var v ) ? v : null;
		float s = Math.Clamp( (float)Skill, 1, 5 );
		var (lo, hi) = s <= 4 ? (1, 4) : (4, 5);
		float t = (s - lo) / (hi - lo);
		var a = At( lo );
		var b = At( hi );
		if ( a is null && b is null ) return Text( name ) is { } text && float.TryParse( text, System.Globalization.CultureInfo.InvariantCulture, out var n ) ? n : fallback;
		return MathX.Lerp( a ?? b.Value, b ?? a.Value, t );
	}

	BotScript _default;

	/// <summary>One skill block's text for a characteristic: the character's own, else default_c.c's.</summary>
	string Block( string name, int skill )
	{
		if ( Text( name ) is null && _character is null ) return null;
		if ( _character is not null && _character.Constants.TryGetValue( name, out var key ) && int.TryParse( key.ToString(), out var index ) )
		{
			if ( _character.Skills.TryGetValue( skill, out var own ) && own.GetValueOrDefault( index ) is { } mine ) return mine;
			if ( _default is null && GameData.Find( Game ) is { } game ) _default = BotFileReader.Load( game.Fs.ReadText, "botfiles/bots/default_c.c" );
			if ( _default is not null && _default.Skills.TryGetValue( skill, out var basic ) && basic.GetValueOrDefault( index ) is { } theirs ) return theirs;
		}
		return null;
	}

	string Text( string name )
	{
		if ( _character is null )
		{
			if ( GameData.Find( Game ) is not { } game ) return null;
			_character = BotFileReader.Load( game.Fs.ReadText, Script );
		}
		if ( _character is null || !_character.Constants.TryGetValue( name, out var key ) ) return null;
		if ( !int.TryParse( key.ToString(), out var index ) ) return null;
		foreach ( var skill in _character.Skills.OrderBy( s => Math.Abs( Convert.ToSingle( s.Key ) - Skill ) ) )
		{
			if ( skill.Value.GetValueOrDefault( index ) is { } value ) return value;
		}
		return null;
	}

	/// <summary>The weapon the bot's weapon weights like best for this distance.</summary>
	void ChooseWeapon( float distance )
	{
		if ( _weaponWeights is null && Text( "CHARACTERISTIC_WEAPONWEIGHTS" ) is { } file && GameData.Find( Game ) is { } game )
			_weaponWeights = BotFileReader.Load( game.Fs.ReadText, $"botfiles/{file}" );
		if ( _weaponWeights is null ) return;

		var slots = new Dictionary<int, string>();
		foreach ( var (name, value) in _weaponWeights.Constants )
		{
			if ( (name.StartsWith( "INVENTORY_" ) || name.StartsWith( "ENEMY_" )) && int.TryParse( value.ToString(), out var slot ) )
				slots[slot] = name;
		}
		int Have( int slot ) => !slots.TryGetValue( slot, out var name ) ? 0
			: name == "ENEMY_HORIZONTAL_DIST" ? (int)distance : Holding( name );

		float best = 0;
		foreach ( var weapon in _weapons )
		{
			if ( weapon.AmmoInventory is { } ammo && _ammo.GetValueOrDefault( ammo ) <= 0 ) continue;
			if ( weapon.Speed == 0 && distance > weapon.Range ) continue;
			if ( !_weaponWeights.Weights.TryGetValue( weapon.Name, out var weight ) ) continue;
			float value = weight.Evaluate( Have );
			if ( value <= best ) continue;
			best = value;
			_weapon = weapon;
		}
	}

	static readonly List<(float Distance, Component Who)> Seen = new();

	/// <summary>The closest living bot or player in plain view. Nothing is allocated: this runs for every bot, several times a second.</summary>
	Component FindEnemy()
	{
		var eye = Origin + Vector3.Up * U( 26 );
		float range = SightRange * SightRange;
		Seen.Clear();
		foreach ( var b in Registry<Bot>.All )
		{
			if ( b == this || b._dead || (Match.Teams && b.Team == Team) ) continue;
			float d = (b.WorldPosition - WorldPosition).LengthSquared;
			if ( d < range && !b.Powered( "item_invis" ) ) Seen.Add( (d, b) );
		}
		foreach ( var p in Scene.GetAllComponents<PlayerController>() )
		{
			if ( Q3Settings.Unseen( p.GameObject ) ) continue;
			float d = (p.WorldPosition - WorldPosition).LengthSquared;
			if ( d < range ) Seen.Add( (d, p) );
		}
		if ( Seen.Count == 0 ) return null;
		Seen.Sort( ( x, y ) => x.Distance.CompareTo( y.Distance ) );

		foreach ( var (_, c) in Seen )
		{
			var tr = Scene.Trace.Ray( eye, c.WorldPosition + Vector3.Up * U( 40 ) ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "missile", "playerclip" ).Run();
			if ( !tr.Hit || (tr.GameObject.IsValid() && tr.GameObject.Root == c.GameObject.Root) ) return c;
		}
		return null;
	}

	/// <summary>
	/// Turn towards a direction as BotChangeViewAngles does: every 100 ms think the view moves VIEW_FACTOR of the way,
	/// at most VIEW_MAXCHANGE (at least 240) degrees a second. Spread over the ticks between thinks.
	/// </summary>
	void Turn( Vector3 direction )
	{
		_viewFactor ??= Math.Clamp( Trait( "CHARACTERISTIC_VIEW_FACTOR", 0.75f ), 0.01f, 1 );
		// VIEW_MAXCHANGE is degrees a second, as the character file gives it for its skill
		_viewMax ??= Math.Clamp( Trait( "CHARACTERISTIC_VIEW_MAXCHANGE", 180 ), 1, 1800 );
		float yaw = WorldRotation.Yaw();
		float diff = MathX.DeltaDegrees( yaw, Rotation.LookAt( direction ).Yaw() );
		float move = diff * (1 - MathF.Pow( 1 - _viewFactor.Value, Time.Delta / 0.1f ));
		float max = _viewMax.Value * Time.Delta;
		WorldRotation = Rotation.FromYaw( yaw + Math.Clamp( move, -max, max ) );
	}

	float? _viewFactor, _viewMax;

	void Fight()
	{
		if ( _nextLook )
		{
			_nextLook = 0.3f;
			if ( _enemy.IsValid() && Q3Settings.Unseen( _enemy.GameObject ) ) _enemy = null;
			var seen = FindEnemy();
			if ( seen != _enemy && seen is not null ) _reacted = Trait( "CHARACTERISTIC_REACTIONTIME", 1 ) * 0.4f;
			if ( seen is null && _enemy.IsValid() && _enemy is not Bot { _dead: true } ) Chase();
			_enemy = seen;
			if ( seen is not null ) _lastSeen = seen.WorldPosition;
			// (as BotChooseWeapon in the seek nodes: a weapon picked up while roaming is in hand before the next fight)
			ChooseWeapon( _enemy.IsValid() ? (_enemy.WorldPosition - WorldPosition).Length : U( 400 ) );
		}
		if ( !_enemy.IsValid() || _enemy is Bot { _dead: true } )
		{
			Dodging = false;
			return;
		}

		var eye = Origin + Vector3.Up * U( 26 );
		var target = _enemy.WorldPosition + Vector3.Up * U( 36 );
		// skilled bots lead their missiles
		if ( _weapon.Speed > 0 && _enemy is Bot other && Trait( "CHARACTERISTIC_AIM_SKILL", 0.5f ) > 0.4f )
			target += other.Velocity * ((target - eye).Length / _weapon.Speed);
		// as the game's skilled bots with a splash weapon: aim at the floor under an enemy standing on it
		if ( _weapon.SplashRadius > 0 && _weapon.Speed > 0 && !_weapon.Lobbed && Trait( "CHARACTERISTIC_AIM_SKILL", 0.5f ) > 0.5f )
		{
			var feet = target - Vector3.Up * U( 32 );
			var under = Scene.Trace.Ray( feet + Vector3.Up * U( 4 ), feet - Vector3.Up * U( 16 ) ).WithoutTags( "npc", "player", "trigger", "missile" ).Run();
			var clear = Scene.Trace.Ray( eye, feet ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "npc", "player", "trigger", "missile" ).Run();
			if ( under.Hit && !clear.Hit ) target = feet;
		}
		if ( _weapon.Lobbed )
		{
			float time = (target - eye).Length / _weapon.Speed;
			target += Vector3.Up * (U( 400 ) * time * time);
		}

		var aim = (target - eye).Normal;
		Turn( aim.WithZ( 0 ).Normal );
		if ( Roam || Aggressive ) Dodge( aim );
		if ( !_reacted || !_nextShot ) return;
		if ( _weapon.Speed == 0 && (target - eye).Length > _weapon.Range + U( 16 ) ) return;
		float facing = WorldRotation.Yaw();
		float wanted = Rotation.LookAt( aim ).Yaw();
		if ( MathF.Abs( MathX.DeltaDegrees( facing, wanted ) ) > 25 ) { _nextShot = 0.05f; return; }
		// as BotCheckAttack: a splash weapon is not fired when what it would hit is inside its own blast radius
		if ( _weapon.SplashRadius > 0 && Scene.Trace.Ray( eye, eye + aim * _weapon.SplashRadius ).IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( "trigger", "missile", "playerclip" ).Run() is { Hit: true } )
		{
			_nextShot = 0.1f;
			return;
		}
		if ( _weapon.AmmoInventory is { } slot )
		{
			if ( _ammo.GetValueOrDefault( slot ) <= 0 )
			{
				ChooseWeapon( (target - eye).Length );
				return;
			}
			if ( !Q3Settings.InfiniteAmmo ) _ammo[slot]--;
		}
		_nextShot = _weapon.Interval / (Powered( "item_haste" ) ? 1.3f : 1);

		// as the game's bots: the shot goes where the bot is looking, not where it wants to look, and only once the
		// target is inside its weapon's field of view; the turn lag (VIEW_FACTOR, VIEW_MAXCHANGE) is what makes weak bots
		// miss what moves
		var looking = Rotation.From( Rotation.LookAt( aim ).Pitch(), facing, 0 ).Forward;
		// the game's bot aim error: the aim point is off by up to 20 units across, and below 0.8 accuracy the direction is
		// off on each axis, both times (1 - accuracy) for this weapon (the old 0.08 made the machinegun deadly)
		float miss = 1 - Accuracy;
		float distance = MathF.Max( 1, (target - eye).Length );
		var off = new Vector3( Sandbox.Game.Random.Float( -1, 1 ), Sandbox.Game.Random.Float( -1, 1 ), 0 ) * (U( 20 ) * miss / distance);
		aim = (looking + off).Normal;
		// as BotAimAtEnemy: below 0.8 accuracy each axis of the direction is off by up to 0.3 times (1 - accuracy). (It
		// once cut the frag rate to 57% of the game's: the bots were thinner targets then, a capsule, and blasts were
		// measured to the middle of a body, not its box)
		if ( Accuracy < 0.8f )
			aim = (aim + new Vector3( Sandbox.Game.Random.Float( -1, 1 ), Sandbox.Game.Random.Float( -1, 1 ), Sandbox.Game.Random.Float( -1, 1 ) ) * (0.3f * miss)).Normal;
		Fire( eye, aim );
	}

	void Fire( Vector3 eye, Vector3 aim )
	{
		GetComponent<BotAnimator>()?.Attack();
		// a rail shot that misses breaks the run; a hit counts it again
		if ( _weapon.Class != "weapon_railgun" ) _rails = 0;
		Arsenal.Fire( Scene, _weapon, GameObject, eye, aim, Powered( "item_quad" ) ? 3 : 1, Game );
	}

	/// <summary>How it moved over the last tick.</summary>
	public Vector3 Velocity { get; private set; }

	/// <summary>Pick items to walk to when it has nothing else to do.</summary>
	[Property] public bool Roam { get; set; } = true;

	/// <summary>Shoot whatever it can see.</summary>
	[Property] public bool Aggressive { get; set; } = true;

	public bool Alive => !_dead;

	/// <summary>True while it still has a route to walk.</summary>
	public bool Travelling => _steps is not null;

	/// <summary>Drop the route it is on.</summary>
	public void Stop()
	{
		_steps = null;
		Velocity = Vector3.Zero;
	}

	/// <summary>A random spawn point or item spot more than 256 away that has a route: tried a few times.</summary>
	void Wander()
	{
		var places = Scene.GetAllComponents<SpawnPoint>().Select( p => p.WorldPosition )
			.Concat( Registry<ItemSpot>.All.Where( i => i.IsValid() ).Select( i => i.WorldPosition ) )
			.Where( p => (p - WorldPosition).Length > U( 256 ) ).ToArray();
		for ( int tries = 0; tries < 4 && places.Length > 0 && _steps is null; tries++ )
			GoTo( Sandbox.Game.Random.FromArray( places ) );
	}

	/// <summary>Walk to a place (feet or item position). Returns the expected seconds, or null if there is no route.</summary>
	public float? GoTo( Vector3 target )
	{
		_planner ??= CreatePlanner();
		Settle();
		if ( _router?.Route( Origin, target, CanRocketJump ) is not { } path ) return null;
		// a place the pad's flight itself passes is not gone back to after landing (it would fly the pad again)
		_sentTo = target;
		_steps = path.Steps;
		_goal = -1;
		_step = 0;
		_progress = 0;
		_from = Origin;
		return path.Seconds;
	}

	protected override void OnEnabled() => Registry<Bot>.Add( this );
	protected override void OnDisabled() => Registry<Bot>.Remove( this );

	protected override void OnFixedUpdate()
	{
		if ( IsProxy ) return;

		if ( _dead )
		{
			if ( _respawn )
			{
				// without respawning, the corpse goes after a while
				if ( Q3Settings.Respawn ) Respawn();
				else GameObject.Destroy();
			}
			return;
		}

		if ( Carried() ) return;
		Decay();
		FallScream();
		Hop();
		// players are held off whether the bot walks, stands or falls
		foreach ( var player in Scene.GetAllComponents<PlayerController>() ) Block( player );
		if ( GetComponent<BotAnimator>() is { } animator )
		{
			if ( _heldFor != _weapon )
			{
				_heldFor = _weapon;
				_heldPath = $"models/weapons2/{Folder( _weapon )}/{Folder( _weapon )}.md3";
			}
			animator.Held = _heldPath;
		}

		if ( Match.Teams && Team == 0 ) Team = Match.Balance();
		GetComponent<BotAnimator>()?.Team( !Match.Teams ? null : Team == Q3Match.Red ? "red" : Team == Q3Match.Blue ? "blue" : null );
		if ( Roam ) Objective();

		if ( _steps is null )
		{
			Velocity = Vector3.Zero;
			if ( Fall() ) { Collect(); return; }
			// on to where it was sent, unless the flight already took it there (an item hanging in the pad's throw)
			if ( _resume is { } resume ) { _resume = null; if ( (resume - WorldPosition).WithZ( 0 ).Length > U( 48 ) ) GoTo( resume ); }
			Collect();
			if ( Aggressive ) Fight();
			if ( !Roam || Dodging || _staying || !_think || CampNow() ) return;
			_think = 1;
			Plan();
			// nowhere to go from here for a while (a ledge with no way off): start again, as the game's bots do
			// no item worth going for (a lone bot, or a map with few items): roam to a random place, as BotRoamGoal
			// does, rather than stand and be respawned elsewhere
			if ( _steps is null ) Wander();
			if ( _steps is not null ) _lost = 0;
			else if ( _lost > 10 )
			{
				_lost = 0;
				Respawn();
			}
			return;
		}

		_lost = 0;
		NearbyGoal();
		var before = WorldPosition;
		Move( Time.Delta * (Powered( "item_haste" ) ? 1.3f : 1) );
		Separate();
		Velocity = (WorldPosition - before) / Time.Delta;
		Collect();
		Footsteps();
		if ( Aggressive ) Fight();
	}

	TimeSince _lost;
	Vector3? _resume, _sentTo;

	/// <summary>Carrying a rocket launcher with the health to spend on a jump.</summary>
	public bool CanRocketJump => Has( "weapon_rocketlauncher" ) && Health > 60;

	TimeUntil _nextNearby;

	/// <summary>
	/// As the game's bots on the way to a long-term goal (BotNearbyGoal): every so often, an item within a second and a half
	/// of travel that is worth having is picked up on the way. This is how they collect shards, ammo and small health.
	/// </summary>
	bool _onNearby;

	void NearbyGoal()
	{
		// as BotNearbyGoal, a nearby item is gone for until it is reached (or given up): picking again on the way made
		// two items next to each other swap as the goal for ever and the bot turned back and forth on the spot
		if ( _onNearby || !Roam || !_nextNearby || _planner is null || _enemy.IsValid() || Order != Q3Order.Free ) return;
		_nextNearby = 0.5f;
		if ( _steps is null || _step >= _steps.Count || _steps[_step].Travel is not (AasTravel.Walk or AasTravel.Crouch) ) return;
		// a flag carrier only looks a short way (range 50 rather than 150)
		float range = Match.Mode == Q3Mode.CaptureTheFlag && Match.Flags.Any( f => f.Carrier == this ) ? 0.5f : 1.5f;
		if ( _planner.Nearby( Origin, Time.Now, range, _goal ) is not { } near ) return;
		(_goal, _steps) = near;
		_onNearby = true;
		_step = 0;
		_progress = 0;
		_from = Origin;
	}

	void Plan()
	{
		_planner ??= CreatePlanner();

		Settle();
		// standing at a big item that is about to come back: wait for it
		if ( _planner is { } held && _goal >= 0 && held.WaitingAt( _goal, Origin ) ) return;
		if ( _planner?.Choose( Origin, Time.Now ) is not { } choice ) return;
		_onNearby = false;
		(_goal, _steps) = choice;
		_step = 0;
		_progress = 0;
		_from = Origin;
	}

	/// <summary>Capture the flag: what matters more than the next item.</summary>
	void Objective()
	{
		if ( !_objective ) return;
		_objective = 2;
		if ( FollowOrder() || Match.Mode != Q3Mode.CaptureTheFlag ) return;

		var enemy = Match.FlagOf( Team == Q3Match.Red ? Q3Match.Blue : Q3Match.Red );
		var own = Match.FlagOf( Team );
		if ( enemy is null || own is null ) return;

		// every third team mate stays to guard unless there is a flag to chase
		var mates = Registry<Bot>.All.Where( b => b.Team == Team ).OrderBy( b => b.GameObject.Id ).ToList();
		// the team leader picks who guards each time the flags change (BotCTFOrders): the mate nearest its own base, one in
		// three, so the guard is not always the same bot
		var status = (own.AtHome, own.Carrier.IsValid(), enemy.Carrier.IsValid() ? enemy.Carrier.GameObject.Id : default);
		if ( !Guards.TryGetValue( Team, out var pick ) || pick.Status != status || !pick.Bots.All( g => g.IsValid() ) )
		{
			var home = own.Home.WorldPosition;
			var free = mates.Where( m => m.Order == Q3Order.Free && enemy.Carrier != m ).OrderBy( m => (m.WorldPosition - home).LengthSquared ).ToList();
			Guards[Team] = pick = (status, free.Take( mates.Count / 3 ).ToList());
		}
		bool guard = Order == Q3Order.Free && pick.Bots.Contains( this );

		Vector3? to = enemy.Carrier == this ? own.Home.WorldPosition
			: !own.AtHome ? own.Position
			: guard ? null
			: enemy.Carrier.IsValid() ? enemy.Carrier.WorldPosition
			: enemy.Position;

		// what the game's bots tell their team as their job changes (teamplay.h)
		var flagName = Team == Q3Match.Red ? "red flag" : "blue flag";
		var role = enemy.Carrier == this ? "ctf_gotflag"
			: !own.AtHome ? "returnflag_start"
			: guard ? "defend_start"
			: enemy.Carrier.IsValid() ? "accompany_start"
			: "captureflag_start";
		if ( role != _role )
		{
			_role = role;
			TeamChat( role, role == "accompany_start" ? (enemy.Carrier as Bot)?.DisplayName ?? "you" : flagName );
		}
		// a team leader, as BotTeamAI elects one: the first of the team announces itself once, a little after the start
		if ( !_announced && mates.Count > 1 && mates[0] == this && _alive > 10 )
		{
			_announced = TeamChat( "iamteamleader", DisplayName );
		}
		if ( to is { } target && (target - Origin).Length > U( 40 ) ) GoTo( target );
	}

	bool _staying;
	Q3Weapon _heldFor;
	string _heldPath;
	GameObject _leader;
	Vector3 _post, _orderTarget;

	public Q3Order Order { get; private set; }

	/// <summary>Take an order from a player.</summary>
	public void Obey( Q3Order order, GameObject from )
	{
		Order = order;
		_leader = from;
		_post = Origin;
		_staying = false;
		_objective = 0;
		Stop();
		if ( Order != Q3Order.Free ) Match.Say( $"{DisplayName}: {order switch { Q3Order.Follow => "Right behind you.", Q3Order.Defend => "Holding here.", _ => "Going in." }}" );
	}

	/// <summary>True while an order decides where to go.</summary>
	bool FollowOrder()
	{
		_staying = false;
		Vector3? to = null;
		var flags = Match.Mode == Q3Mode.CaptureTheFlag;
		switch ( Order )
		{
			case Q3Order.Follow when _leader.IsValid():
				to = _leader.WorldPosition + Vector3.Up * OriginHeight;
				break;
			case Q3Order.Defend:
				to = flags && Match.FlagOf( Team ) is { } own ? own.Position : _post;
				break;
			case Q3Order.Attack when !flags:
				to = Registry<Bot>.All.Where( b => b != this && b.Alive && !(Match.Teams && b.Team == Team) )
					.OrderBy( b => (b.WorldPosition - WorldPosition).LengthSquared ).FirstOrDefault()?.WorldPosition + Vector3.Up * OriginHeight;
				break;
			default:
				return false;
		}
		if ( to is not { } target ) return false;

		// close enough: wait here, and look for items again once the order changes
		if ( (target - Origin).Length < U( 128 ) )
		{
			Stop();
			_staying = true;
		}
		// replanning on the way makes it double back, so only when the target has moved
		else if ( !Travelling || (target - _orderTarget).Length > U( 96 ) )
		{
			_orderTarget = target;
			GoTo( target );
		}
		return true;
	}

	string _role;
	static readonly Dictionary<int, ((bool, bool, Guid) Status, List<Bot> Bots)> Guards = new();
	bool _announced;
	TimeSince _alive;
	TimeSince _teamSpoke = 100;

	/// <summary>
	/// A line to the team from teamplay.h, which the character's chat file includes. Team chat is not held back by the
	/// 25 s chat gap (the game's bots send these as orders and reports), only kept from repeating within 8 s.
	/// </summary>
	public bool TeamChat( string type, string about )
	{
		if ( !Q3Settings.Chat || _teamSpoke < 8 ) return false;
		if ( Text( "CHARACTERISTIC_CHAT_FILE" ) is not { } file || GameData.Find( Game ) is not { } game ) return false;
		_chat ??= BotFileReader.Load( game.Fs.ReadText, $"botfiles/{file}" );
		var name = Text( "CHARACTERISTIC_CHAT_NAME" );
		if ( _chat is null || name is null || !_chat.Chats.TryGetValue( name, out var types ) || !types.TryGetValue( type, out var lines ) || lines.Count == 0 ) return false;
		_teamSpoke = 0;
		Match.Say( $"({(Team == Q3Match.Red ? "red" : "blue")}) {DisplayName}: {Fill( Sandbox.Game.Random.FromList( lines ), about )}" ); return true;
	}

	/// <summary>Say a line of this kind from the bot's chat file.</summary>
	public void Chat( string type, string about )
	{
		// TIME_BETWEENCHATTING is 25 s in the game's bot chat, and bots keep quiet in a one-on-one
		if ( !Q3Settings.Chat || _spoke < 25 || Registry<Bot>.All.Count() + Scene.GetAllComponents<PlayerController>().Count() <= 2 || Sandbox.Game.Random.Float() > Trait( "CHARACTERISTIC_CHAT_" + (type.StartsWith( "kill" ) ? "KILL" : "DEATH"), 0.3f ) * 0.5f ) return;
		if ( Text( "CHARACTERISTIC_CHAT_FILE" ) is not { } file || GameData.Find( Game ) is not { } game ) return;

		_chat ??= BotFileReader.Load( game.Fs.ReadText, $"botfiles/{file}" );
		var name = Text( "CHARACTERISTIC_CHAT_NAME" );
		if ( _chat is null || name is null || !_chat.Chats.TryGetValue( name, out var types ) || !types.TryGetValue( type, out var lines ) || lines.Count == 0 ) return;

		_spoke = 0;
		var line = Fill( Sandbox.Game.Random.FromList( lines ), about );
		Match.Say( $"{DisplayName}: {line}" );
	}

	/// <summary>Spawned in the air: stand on whatever is below first.</summary>
	void Settle()
	{
		var floor = Scene.Trace.Ray( Origin, Origin + Vector3.Down * U( 4096 ) ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( floor.Hit && !floor.StartedSolid ) Origin = floor.HitPosition + Vector3.Up * OriginHeight;
	}

	BBox[] _hurt;

	/// <summary>An item inside a trigger_hurt volume (the void under q3dm17): the route there is a drop to death, so it is no goal.</summary>
	/// <summary>The throw of the jump pad trigger at a place (an AAS jump pad link starts on it).</summary>
	(Vector3 Velocity, float Gravity)? PadThrow( Vector3 at )
	{
		// the AAS link starts near the pad, not always inside its trigger: the closest pad within reach
		JumpPad best = null;
		float bestDistance = U( 96 );
		foreach ( var pad in Scene.GetAllComponents<JumpPad>() )
		{
			if ( pad.GetComponent<Collider>() is not { } c ) continue;
			var box = c.GetWorldBounds();
			float d = (box.ClosestPoint( at ) - at).Length;
			if ( d < bestDistance ) { bestDistance = d; best = pad; }
		}
		if ( best is null ) return null;
		var v = best.LaunchVelocity( at );
		return v.LengthSquared > 1 ? (v, Gravity) : null;
	}

	bool InHurtVolume( Vector3 at )
	{
		_hurt ??= Scene.GetAllComponents<Q3Hurt>().Where( h => h.Damage >= 50 && h.GetComponent<Collider>().IsValid() )
			.Select( h => h.GetComponent<Collider>().GetWorldBounds() )
			// and lava or slime: the game's bots never travel through them (TFL_DEFAULT), so an item in there is no goal
			.Concat( Scene.GetAllComponents<Liquid>().Where( l => l.Type != LiquidType.Water && l.GetComponent<Collider>().IsValid() )
				.Select( l => l.GetComponent<Collider>().GetWorldBounds().Grow( U( 8 ) ) ) ).ToArray();
		foreach ( var b in _hurt ) if ( b.Contains( at ) ) return true;
		return false;
	}

	BotPlanner CreatePlanner()
	{
		var map = Scene.GetAllComponents<BotMap>().FirstOrDefault();
		// a map not loaded by the mount (a sandbox map): bots walk its navmesh
		if ( map is null && Networking.IsHost ) { map = Scene.AddComponent<BotMap>(); map.Game = Game; }
		var game = GameData.Find( Game );
		if ( (_router = map?.Router()) is null || game is null ) return null;
		if ( _router is AasRouter aas && aas.Avoid is null ) aas.Avoid = InHurtVolume;
		if ( _router is AasRouter thrown && thrown.PadThrow is null ) thrown.PadThrow = PadThrow;

		var character = BotFileReader.Load( game.Fs.ReadText, Script );
		if ( character is null || !character.Constants.TryGetValue( "CHARACTERISTIC_ITEMWEIGHTS", out var key ) ) return null;
		var file = character.Skills.Values.Select( s => s.GetValueOrDefault( (int)key ) ).FirstOrDefault( v => v is not null );
		var weights = file is null ? null : BotFileReader.Load( game.Fs.ReadText, $"botfiles/{file}" );
		if ( weights is null ) return null;

		var spots = Registry<ItemSpot>.All.Where( s => s.IsValid() && s.Scene == Scene ).ToArray();
		// positions taken once: a dropped weapon's spot can be destroyed while a planner still holds it
		var places = spots.Select( s => s.WorldPosition ).ToArray();
		var goals = spots.Select( s => new BotGoal( s.ClassName, places[Array.IndexOf( spots, s )] ) ).ToList();
		return new BotPlanner( _router, goals, weights, Holding, i => spots[i].IsValid() && spots[i].GameObject.IsValid() && spots[i].Available && !InHurtVolume( places[i] ) ) { Eta = i => spots[i].IsValid() ? spots[i].SecondsLeft : 0, Tricks = () => CanRocketJump };
	}

	TimeSince _blocked;
	bool _waiting;

	/// <summary>A closed door is in the way: stand until it opens, but not for ever.</summary>
	bool DoorAhead()
	{
		if ( _steps is null || _step >= _steps.Count ) return false;
		var heading = (_steps[_step].To - _from).WithZ( 0 );
		if ( heading.LengthSquared < 1 ) return false;

		var from = Origin + Vector3.Up * U( 16 );
		var tr = Scene.Trace.Ray( from, from + heading.Normal * U( 32 ) ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( !tr.Hit || tr.GameObject?.Components.GetInAncestorsOrSelf<Mover>() is not { } door )
		{
			_waiting = false;
			return false;
		}

		if ( !_waiting ) _blocked = 0;
		_waiting = true;
		// a shot or a touch opens most doors
		door.Touched( GameObject );
		return _blocked < 3;
	}

	/// <summary>How many times a bot stopped waiting for or riding a platform (for tests).</summary>
	public static int GaveUp;

	Bobbing _ride;
	/// <summary>The moving platform it rides or stands on, if any: what carries it does not crush it.</summary>
	public Bobbing Platform => _ride.IsValid() ? _ride : _deck.IsValid() ? _deck : null;
	Vector3 _rideAt;
	object _rideRoute;
	int _rideStep;
	TimeSince _riding;
	Vector3 _boardFrom;

	/// <summary>
	/// On a moving platform step: wait for the platform, stand on it, and step off at the far side.
	/// True while the bot is waiting or being carried. A platform that never comes is given up on.
	/// </summary>
	bool Ride( BotStep step )
	{
		if ( step.Travel != AasTravel.FuncBob ) return false;
		if ( _rideRoute != _steps || _rideStep != _step )
		{
			(_rideRoute, _rideStep, _ride, _riding) = (_steps, _step, null, 0);
		}
		if ( _progress > 0 ) return false;

		if ( _ride is null )
		{
			if ( _riding > 15 ) { GaveUp++; return false; }
			foreach ( var platform in Scene.GetAllComponents<Bobbing>() )
			{
				// a lift: only the one that also goes to where this step ends
				var shape = platform.GetComponent<Collider>();
				if ( MathF.Abs( platform.Axis.Normal.z ) > 0.7f && shape is not null && (shape.GetWorldBounds().ClosestPoint( step.To ) - step.To).WithZ( 0 ).Length > U( 224 ) ) continue;
				if ( Deck( platform, _from, U( 200 ) ) is not { } deck ) continue;
				_ride = platform;
				_rideAt = deck - platform.WorldPosition;
				_riding = 0;
				_boardFrom = Origin;
				break;
			}
			if ( _ride is null ) return true;
		}

		if ( !_ride.IsValid() || _riding > 20 ) { GaveUp++; return false; }
		// stepped onto over a quarter second, not put there in one tick (it snapped 50-136 units)
		var onDeck = _ride.WorldPosition + _rideAt + Vector3.Up * OriginHeight;
		Origin = _riding < 0.25f ? Vector3.Lerp( _boardFrom, onDeck, _riding / 0.25f ) : onDeck;
		if ( _riding < 0.25f ) return true;
		// stepping off is a jump, which carries further than stepping on
		if ( Deck( _ride, step.To, U( 224 ) ) is null ) return true;

		// walked off over the gap, not put down at the far side (it snapped 110-238 units)
		_from = Origin;
		_progress = 0.001f;
		return false;
	}

	/// <summary>Where on the platform someone at this place could step to or from right now, or null.</summary>
	Vector3? Deck( Bobbing platform, Vector3 origin, float reach )
	{
		if ( platform.GetComponent<Collider>() is not { } box ) return null;
		var bounds = box.GetWorldBounds();
		var near = bounds.ClosestPoint( origin ).WithZ( 0 );
		if ( (origin.WithZ( 0 ) - near).Length > reach ) return null;

		// a little way in from the edge, and level with the feet
		var at = near + (bounds.Center.WithZ( 0 ) - near).ClampLength( U( 24 ) );
		var feet = origin.z - OriginHeight;
		foreach ( var hit in Scene.Trace.Ray( at.WithZ( feet + U( 40 ) ), at.WithZ( feet - U( 40 ) ) ).IgnoreGameObjectHierarchy( GameObject ).RunAll() )
		{
			if ( !hit.StartedSolid && hit.GameObject == platform.GameObject ) return hit.HitPosition;
		}
		return null;
	}

	// In the game another player's body is drawn between the server's snapshots, so a staircase reads as a slope.
	// Here the drawn body follows the origin's height closely while walking (never more than MAX_STEP_CHANGE, 32, behind),
	// and exactly in the air, on movers and when teleported.
	const float StepFollow = 0.1f;
	static float MaxStepChange => U( 32 );
	float _offEdge;
	float _hopZ, _hopSpeed;
	TimeUntil _nextHop;

	/// <summary>
	/// As BotAttackMove: in a fight a bot jumps, with the character's CHARACTERISTIC_JUMPER as the
	/// chance; a jump leaves the ground at the game's JUMP_VELOCITY of 270 and falls back under gravity.
	/// </summary>
	void Hop()
	{
		if ( _hopZ > 0 || _hopSpeed > 0 )
		{
			_hopSpeed -= Gravity * Time.Delta;
			_hopZ = MathF.Max( 0, _hopZ + _hopSpeed * Time.Delta );
			if ( _hopZ <= 0 ) _hopSpeed = 0;
		}
		else if ( !_dead && _enemy.IsValid() && !InAir && _nextHop )
		{
			// checked every think (100 ms), at most one jump a second (attackjump_time)
			_nextHop = 0.1f;
			if ( Sandbox.Game.Random.Float() < Trait( "CHARACTERISTIC_JUMPER", 0 ) ) { _hopSpeed = U( 270 ); _nextHop = 1; }
		}
		foreach ( var child in GameObject.Children )
			if ( child.Name is "Collider" ) child.LocalPosition = child.LocalPosition.WithZ( _hopZ );
	}

	/// <summary>
	/// Bodies are solid to each other, as player boxes are in the game (32 wide, 56 high): a bot that walked into another
	/// one, or into a player, is pushed back out to the box's edge.
	/// </summary>
	void Separate()
	{
		if ( _dead ) return;
		foreach ( var other in Registry<Bot>.All )
		{
			if ( other == this || !other.Alive ) continue;
			PushOut( other.WorldPosition );
		}
	}

	/// <summary>
	/// A player walking into a bot is stopped at its box, as against any other player in the game: the bot used to be
	/// shoved aside instead, so the player seemed to walk through it.
	/// </summary>
	void Block( PlayerController player )
	{
		if ( player.IsProxy ) return;
		var gap = (player.WorldPosition - WorldPosition).WithZ( 0 );
		if ( MathF.Abs( WorldPosition.z - player.WorldPosition.z ) >= U( 56 ) || gap.Length >= U( 32 ) ) return;
		var away = gap.Length > 0.1f ? gap.Normal : -WorldRotation.Forward;
		// the one that walked in gives way: a bot walking into a standing player (or a player against a wall) is the
		// one put back
		bool playerMoving = player.Body.IsValid() && Vector3.Dot( player.Body.Velocity.WithZ( 0 ), -away ) > Vector3.Dot( Velocity.WithZ( 0 ), away );
		var to = WorldPosition.WithZ( player.WorldPosition.z ) + away * U( 32 );
		var wall = Scene.Trace.Ray( player.WorldPosition + Vector3.Up * U( 24 ), to + Vector3.Up * U( 24 ) ).IgnoreGameObjectHierarchy( player.GameObject )
			.WithoutTags( "trigger", "missile", "npc", "player" ).Run();
		if ( !playerMoving || wall.Hit ) { PushOut( player.WorldPosition ); return; }
		player.WorldPosition = to;
		if ( player.Body.IsValid() )
		{
			var v = player.Body.Velocity;
			float into = Vector3.Dot( v, -away );
			if ( into > 0 ) player.Body.Velocity = v + away * into;
		}
	}

	void PushOut( Vector3 other )
	{
		var gap = (WorldPosition - other).WithZ( 0 );
		if ( MathF.Abs( WorldPosition.z - other.z ) >= U( 56 ) || gap.Length >= U( 32 ) ) return;
		var away = gap.Length > 0.1f ? gap.Normal : Vector3.Cross( WorldRotation.Forward, Vector3.Up );
		var to = other.WithZ( WorldPosition.z ) + away * U( 32 );
		var wall = Scene.Trace.Ray( Origin, to + Vector3.Up * OriginHeight ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "missile", "npc", "player" ).Run();
		if ( !wall.Hit ) WorldPosition = to;
	}

	/// <summary>
	/// G_KillBox: arriving at a spawn point or out of a teleporter kills whoever stands there (MOD_TELEFRAG, 100000 damage).
	/// </summary>
	void Telefrag()
	{
		foreach ( var other in Registry<Bot>.All.ToArray() )
		{
			if ( other == this || !other.Alive ) continue;
			var d = other.WorldPosition - WorldPosition;
			if ( d.WithZ( 0 ).Length < U( 32 ) && MathF.Abs( d.z ) < U( 56 ) )
			{
				((IDamageable)other).OnDamage( new DamageInfo( 100000, GameObject, GameObject ) { Tags = new TagSet { "telefrag" } } );
				Match.Say( $"{other.DisplayName} was telefragged by {DisplayName}" );
			}
		}
		foreach ( var player in Scene.GetAllComponents<PlayerController>().ToArray() )
		{
			var d = player.WorldPosition - WorldPosition;
			if ( d.WithZ( 0 ).Length < U( 32 ) && MathF.Abs( d.z ) < U( 56 ) && player.Components.GetInAncestorsOrSelf<IDamageable>() is { } victim )
			{
				victim.OnDamage( new DamageInfo( 100000, GameObject, GameObject ) { Tags = new TagSet { "telefrag" } } );
				Match.Say( $"Player was telefragged by {DisplayName}" );
			}
		}
	}

	/// <summary>Off the ground: falling, hopping, or on a jump, pad or rocket-jump step, or past a ledge's edge.</summary>
	public bool InAir => _fallSpeed < -1 || _hopZ > 0 || (_steps is not null && _step < _steps.Count && (_steps[_step].Travel is AasTravel.Jump
		or AasTravel.JumpPad or AasTravel.BarrierJump or AasTravel.WaterJump or AasTravel.RocketJump || (_steps[_step].Travel == AasTravel.WalkOffLedge && _offEdge > 0)));

	/// <summary>How high the bot is off the ground in a jump, for tests.</summary>
	public float HopHeight => _hopZ;

	float? _drawnZ, _stepAt;
	float _stepChange;
	GameObject _visual;

	protected override void OnUpdate() => EaseSteps();

	void EaseSteps()
	{
		if ( !_visual.IsValid() ) _visual = GameObject.Children.FirstOrDefault( c => c.Name == "Model" );
		if ( !_visual.IsValid() ) return;
		// as CG_StepOffset: only a real step (a jump in height in one tick, up to STEPSIZE) is smoothed, and the offset
		// runs out in a straight line over STEP_TIME (200 ms). Slopes and ramps are drawn where the body is, so the
		// feet never trail the ground (an eased follow left them up to 18 inside a ramp, or above it, for a second)
		float z = WorldPosition.z;
		bool walking = !_dead && !InAir;
		float dz = _drawnZ is { } last ? z - last : 0;
		_drawnZ = z;
		if ( walking && MathF.Abs( dz ) >= U( 4 ) && MathF.Abs( dz ) <= U( 18 ) )
		{
			float left = _stepAt is { } at ? MathF.Max( 0, 1 - (Time.Now - at) / 0.2f ) * _stepChange : 0;
			_stepChange = Math.Clamp( left + dz, -MaxStepChange, MaxStepChange );
			_stepAt = Time.Now;
		}
		else if ( !walking ) _stepAt = null;
		float offset = _stepAt is { } since ? -_stepChange * MathF.Max( 0, 1 - (Time.Now - since) / 0.2f ) : 0;
		_visual.LocalPosition = Vector3.Up * (OriginHeight + offset + _hopZ);
	}

	/// <summary>Walk the route for this long, spilling into the following steps.</summary>
	void Move( float delta )
	{
		if ( DoorAhead() ) return;

		// a jump pad touched on the way drops the route mid-step (the bot flies the pad's throw): stop walking it then
		while ( _steps is not null && _step < _steps.Count && delta >= 0 )
		{
			var step = _steps[_step];
			if ( Ride( step ) ) return;
			var span = step.To - _from;
			bool airborne = step.Travel is AasTravel.Jump or AasTravel.JumpPad or AasTravel.WalkOffLedge
				or AasTravel.BarrierJump or AasTravel.WaterJump or AasTravel.RocketJump;

			// the blast that lifts it costs what it costs a player
			if ( step.Travel == AasTravel.RocketJump && _progress == 0 && delta > 0 )
			{
				Effects.Explosion( Game, Arsenal.All.First( w => w.Class == "weapon_rocketlauncher" ), _from - Vector3.Up * OriginHeight );
				Health = MathF.Max( 1, Health - 30 );
			}

			float duration = step.Travel switch
			{
				AasTravel.Teleport => 0,
				_ when airborne => MathF.Max( 0.3f, step.Time / 100f ),
				// a player runs 320 over the ground: climbing stairs does not slow it (the route's slanted line did: 248)
				AasTravel.Walk or AasTravel.Crouch => MathF.Max( span.WithZ( 0 ).Length, MathF.Abs( span.z ) * 0.5f ) / Speed,
				_ => span.Length / Speed
			};

			float needed = (1 - _progress) * duration;
			var heading = span.WithZ( 0 );
			if ( heading.LengthSquared > 1 && !_enemy.IsValid() ) Turn( heading.Normal );

			if ( delta < needed )
			{
				_progress += delta / duration;
				var position = _from + span * _progress;
				if ( airborne && step.Travel != AasTravel.WalkOffLedge )
				{
					// a real throw under gravity: the upward speed that lands on the end point in the step's time
					// (a fixed-height hump floated, then dropped in a straight line)
					float t = _progress * duration;
					float up = (span.z + 0.5f * Gravity * duration * duration) / duration;
					position = _from + span.WithZ( 0 ) * _progress + Vector3.Up * (up * t - 0.5f * Gravity * t * t);
				}
				else if ( step.Travel is AasTravel.Walk or AasTravel.Crouch or AasTravel.WalkOffLedge )
				{
					// stay on stairs and slopes between the route's points; off a ledge, the straight line from the top to
					// the bottom cut through the ledge's edge: walk on the top until it ends, then fall
					float reach = step.Travel == AasTravel.WalkOffLedge ? U( 20 ) + MathF.Max( 0, _from.z - position.z ) : U( 20 );
					var ground = Scene.Trace.Ray( position + Vector3.Up * reach, position - Vector3.Up * U( 64 ) )
						.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "npc", "player", "missile" ).Run();
					if ( step.Travel == AasTravel.WalkOffLedge )
					{
						// on the top while there is floor under it, then a fall under gravity from the edge
						bool onTop = ground.Hit && !ground.StartedSolid && ground.HitPosition.z + OriginHeight >= _from.z - U( 2 );
						if ( onTop ) { _offEdge = 0; position.z = _from.z; }
						else
						{
							_offEdge += delta;
							position.z = MathF.Max( step.To.z, _from.z - 0.5f * Gravity * _offEdge * _offEdge );
						}
					}
					else if ( ground.Hit && !ground.StartedSolid ) position.z = ground.HitPosition.z + OriginHeight;
				}
				Origin = position;
				return;
			}

			delta -= needed;
			Origin = step.To;
			if ( step.Travel == AasTravel.Teleport ) { Transform.ClearInterpolation(); Telefrag(); }
			_from = step.To;
			_progress = 0;
			_offEdge = 0;
			if ( _steps is null ) return;
			if ( ++_step < _steps.Count ) continue;

			// whether or not it got anything, it has seen this spot for now
			if ( _goal >= 0 ) _planner?.Skip( _goal, Time.Now + 5 );
			_steps = null;
			_think = 0;
		}
	}
}

/// <summary>Items turn and float, as they do in the game.</summary>
[Title( "idTech3 Item Bob" ), Category( "idTech3" ), Icon( "autorenew" )]
public sealed class ItemBob : Component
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
