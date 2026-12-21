using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>
/// Dresses a player as a Quake III character: their own body is hidden and the character's model
/// follows them, running and standing as the bots do. In first person neither is drawn.
/// </summary>
[Title( "idTech3 Player Model" ), Category( "idTech3" ), Icon( "accessibility_new" )]
public sealed class Q3PlayerModel : Component, Component.IDamageable.IEvents, IQ3Body, IQ3Wearer
{
	[Property] public string Game { get; set; }
	[Property] public string Character { get; private set; }

	GameObject _body;

	/// <summary>Whether a Quake III body is on.</summary>
	public bool Dressed => _body.IsValid();

	ModelRenderer _renderer;
	readonly List<SkinnedModelRenderer> _hidden = [];

	/// <summary>Wear a character from the game's roster. False when there is no such character.</summary>
	public bool Wear( string game, string name )
	{
		if ( GameData.Find( game ) is not { } data ) return false;
		var prefab = GameObject.GetPrefab( $"mount://{data.Ident}/entities/npcs/{data.Dir}_{name.ToLowerInvariant()}.prefab" );
		if ( prefab is null ) return false;

		// borrow the model and animator of that character's bot, without the bot
		var copy = prefab.Clone( WorldPosition );
		var animator = copy.GetComponent<BotAnimator>();
		var source = copy.GetComponentInChildren<ModelRenderer>();
		if ( animator is null || source is null )
		{
			copy.Destroy();
			return false;
		}

		Remove();
		Game = game;
		Character = name;
		_body = new GameObject( GameObject, true, "q3 body" ) { Flags = GameObjectFlags.NotSaved };
		var visual = new GameObject( _body, true, "Model" ) { LocalPosition = Vector3.Up * Bot.OriginHeight };
		_renderer = visual.AddComponent<ModelRenderer>();
		_renderer.Model = source.Model;
		_renderer.MaterialGroup = source.MaterialGroup;
		var own = _body.AddComponent<BotAnimator>();
		own.Game = animator.Game;
		own.Folder = animator.Folder;
		copy.Destroy();
		Measure( true );
		return true;
	}

	float[] _saved;

	/// <summary>
	/// The game's player is 56 tall and 30 wide, with the eyes 50 above the feet, runs at 320, crouches to 40 at a quarter
	/// of that speed and jumps at 270: with its body on, the sandbox player takes those sizes so the maps fit them as designed.
	/// </summary>
	Vector3? _gravity;

	void Measure( bool q3 )
	{
		if ( GetComponent<PlayerController>() is not { } pc ) return;
		if ( q3 )
		{
			_saved ??= [pc.BodyHeight, pc.BodyRadius, pc.DuckedHeight, pc.EyeDistanceFromTop, pc.RunSpeed, pc.WalkSpeed, pc.DuckedSpeed, pc.JumpSpeed];
			// at the world scale: every length and speed grows, and gravity with them, so jumps reach as far
			var s = Q3Scale.S;
			pc.BodyHeight = 56 * s; pc.BodyRadius = 15 * s; pc.DuckedHeight = 40 * s; pc.EyeDistanceFromTop = 6 * s;
			pc.RunSpeed = 320 * s; pc.WalkSpeed = 160 * s; pc.DuckedSpeed = 80 * s; pc.JumpSpeed = 270 * s;
			// the controller falls at the world's gravity times its body's scale, and the world's gravity is the project's: scale the body
			if ( Scene.IsValid() && pc.Body.IsValid() && Scene.PhysicsWorld.Gravity.Length > 1 ) { _gravity ??= Vector3.One * pc.Body.GravityScale; pc.Body.GravityScale = Q3Scale.Gravity / Scene.PhysicsWorld.Gravity.Length; }
		}
		else if ( _saved is not null )
		{
			pc.BodyHeight = _saved[0]; pc.BodyRadius = _saved[1]; pc.DuckedHeight = _saved[2]; pc.EyeDistanceFromTop = _saved[3];
			pc.RunSpeed = _saved[4]; pc.WalkSpeed = _saved[5]; pc.DuckedSpeed = _saved[6]; pc.JumpSpeed = _saved[7];
			_saved = null;
			if ( _gravity is { } g && pc.Body.IsValid() ) pc.Body.GravityScale = g.x;
			_gravity = null;
		}
	}

	/// <summary>Back to their own body.</summary>
	public void Remove()
	{
		Measure( false );
		_body?.Destroy();
		_body = null;
		foreach ( var renderer in _hidden.Where( r => r.IsValid() ) ) renderer.Enabled = true;
		_hidden.Clear();
	}

	protected override void OnUpdate()
	{
		if ( !_body.IsValid() || GetComponent<PlayerController>() is not { } player ) return;

		foreach ( var renderer in Components.GetAll<SkinnedModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( !renderer.Enabled || renderer.GameObject.Tags.Has( "viewmodel" ) ) continue;
			renderer.Enabled = false;
			_hidden.Add( renderer );
		}

		// the body faces where the player looks, and is not drawn from inside its own head
		_body.WorldRotation = Rotation.FromYaw( player.EyeAngles.yaw );
		if ( _renderer.IsValid() )
		{
			if ( _dead && HealthNow() > 0 ) _dead = false;
			_renderer.Enabled = !_dead && (player.IsProxy || player.ThirdPerson || (Scene.Camera.WorldPosition - player.EyePosition).Length > U( 24 ));
		}

		var animator = _body.GetComponent<BotAnimator>();
		if ( GetComponent<BaseInventoryComponent>()?.ActiveItem is Q3PlayerWeapon weapon )
		{
			var folder = Bot.WeaponFolder( weapon.ClassName );
			animator.Held = folder is null ? null : $"models/weapons2/{folder}/{folder}.md3";
		}
		else animator.Held = null;
	}

	protected override void OnFixedUpdate()
	{
		if ( Dressed ) FallScream();
	}

	/// <summary>One of the character's own sounds, at the player.</summary>
	void Voice( string name )
	{
		if ( _body.GetComponent<BotAnimator>() is not { Folder: { } folder } || GameData.Find( Game ) is not { } data ) return;
		var path = $"sound/player/{folder[(folder.LastIndexOf( '/' ) + 1)..]}/{name}.wav";
		Effects.Play( Game, data.Fs.Exists( path ) ? path : $"sound/player/sarge/{name}.wav", WorldPosition );
	}

	float _lastZ;
	bool _screamed;
	TimeUntil _nextScreamLook;

	/// <summary>Falling fast with no floor close below: the scream, as bots do on maps without pit speakers.</summary>
	void FallScream()
	{
		float dz = Time.Delta > 0 ? (WorldPosition.z - _lastZ) / Time.Delta : 0;
		_lastZ = WorldPosition.z;
		if ( dz > U( -80 ) ) { _screamed = false; return; }
		if ( _screamed || dz > U( -300 ) || !_nextScreamLook ) return;
		_nextScreamLook = 0.1f;
		if ( Scene.GetAllComponents<Speaker>().Any( s => s.CharacterSound?.StartsWith( "falling" ) == true ) ) return;
		if ( Scene.Trace.Ray( WorldPosition, WorldPosition + Vector3.Down * U( 400 ) ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "npc", "player", "trigger" ).Run().Hit ) return;
		_screamed = true;
		Voice( "falling1" );
	}

	const float GibHealth = -40;

	bool _dead;

	/// <summary>The sandbox player's Health, wherever it lives on the object.</summary>
	float HealthNow()
	{
		foreach ( var c in GameObject.Components.GetAll( FindMode.EverythingInSelf ) )
			if ( Sandbox.Game.TypeLibrary.GetType( c.GetType() )?.GetProperty( "Health" ) is { } p && p.GetValue( c ) is float h ) return h;
		return 100;
	}

	/// <summary>
	/// The player is dying: the character falls with its own death animation and stays for a while, or, when the
	/// blow took them below -40, bursts into gibs. The framework's own ragdoll is not made.
	/// </summary>
	void IDamageable.IEvents.OnDying( IDamageable.DyingEvent e )
	{
		if ( e.Victim != GameObject || !Dressed || _body.GetComponent<BotAnimator>() is not { } animator ) return;
		e.CreateRagdoll = false;

		float health = HealthNow();
		_dead = true;

		var at = _body.WorldPosition;
		if ( health <= GibHealth )
		{
			Effects.Gibs( Game, at + Vector3.Up * U( 40 ) );
			return;
		}

		Voice( $"death{Sandbox.Game.Random.Int( 1, 3 )}" );
		Corpse.Leave( animator, _renderer, at, _body.WorldRotation, health );
	}

	protected override void OnDestroy() => Remove();
}

public sealed partial class Q3Match
{
	/// <summary>q3_model sarge, or q3_model none.</summary>
	[ConCmd( "q3_model" )]
	public static void SetModel( string name )
	{
		if ( LocalPlayer is not { } player || Current?.GetAllComponents<BotMap>().FirstOrDefault() is not { } map ) return;
		var worn = player.GameObject.Components.GetOrCreate<Q3PlayerModel>();
		if ( name.Equals( "none", StringComparison.OrdinalIgnoreCase ) ) worn.Destroy();
		else if ( !worn.Wear( map.Game, name ) ) Log.Warning( $"q3_model: no character '{name}'" );
	}
}
