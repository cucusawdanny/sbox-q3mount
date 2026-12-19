using static IdTech3.Q3Scale;
using IdTech3.Formats;

namespace IdTech3;

/// <summary>
/// Plays a player model's own vertex animation the way Quake III's cgame does (CG_PlayerAnimation, CG_PlayerAngles):
/// the legs and the torso are two models, each swapped per animation frame and blended between frames
/// (CG_RunLerpFrame), the torso riding the legs' tag_torso. The legs turn towards where the body travels and the torso
/// towards where it looks, each swinging round at Quake III's pace (CG_SwingAngles). Frame models are built from the
/// MD3 files when first needed and shared between bodies.
/// </summary>
[Title( "idTech3 Bot Animator" ), Category( "idTech3" ), Icon( "animation" )]
public sealed class BotAnimator : Component
{
	[Property] public string Game { get; set; }
	/// <summary>For example "models/players/sarge".</summary>
	[Property] public string Folder { get; set; }

	/// <summary>Legs frames (with their torso tag) and torso frames (with what they hold), by sub-frame.</summary>
	static readonly Dictionary<(string, int), (Model Model, ModelTag? Tag)> LegsFrames = new();
	static readonly Dictionary<(string, int, string), Model> TorsoFrames = new();
	/// <summary>Legs models: a body that starts with one of these already shows split halves.</summary>
	static readonly HashSet<Model> LegsModels = new();

	static float _stamp = -1;
	static int _built;
	/// <summary>Frame models built per update, across all bodies.</summary>
	const int Budget = 4;

	/// <summary>Poses per animation frame: the md3 frames are 15 to 20 a second, and shown as they are they step like Quake 1.</summary>
	const int Steps = 4;
	/// <summary>Frame models built, and the time spent building them (for tests).</summary>
	public static int Built;
	public static double BuiltMs;

	PlayerAnimations _anims;
	string _path;
	ModelRenderer _renderer, _upper;
	string _skin;
	bool _split;
	Vector3 _last;
	Vector3 _velocity;
	TimeUntil _attackDone;

	public void Attack()
	{
		_attackDone = 0.4f;
		_shots++;
	}

	int _shots, _shotsShown;

	/// <summary>The weapon model in its hands.</summary>
	public string Held { get; set; }

	TimeSince _died;
	int _death = -1;

	/// <summary>Play one of the three death animations and stay down.</summary>
	public void Die()
	{
		_death = Sandbox.Game.Random.Int( 0, 2 ) * 2;
		_died = 0;
	}

	public void Revive() => _death = -1;

	string _ownSkin;

	/// <summary>
	/// A team's colours (the model's red or blue skin, as the game puts on team players), or null for the bot's own skin.
	/// </summary>
	public void Team( string colour )
	{
		_ownSkin ??= _skin ?? "";
		var wanted = string.IsNullOrEmpty( colour ) ? _ownSkin : colour;
		if ( wanted == (_skin ?? "") ) return;
		_skin = wanted;
		if ( _renderer.IsValid() && !string.IsNullOrEmpty( _skin ) ) _renderer.MaterialGroup = _skin;
		if ( _upper.IsValid() && !string.IsNullOrEmpty( _skin ) ) _upper.MaterialGroup = _skin;
	}

	protected override void OnStart()
	{
		_renderer = GetComponentInChildren<ModelRenderer>();
		_last = WorldPosition;
		_legsYaw = _torsoYaw = WorldRotation.Yaw();
		if ( !_renderer.IsValid() ) return;
		_skin = _renderer.MaterialGroup;
		var go = new GameObject( _renderer.GameObject, true, "Upper" ) { Flags = GameObjectFlags.NotSaved };
		_upper = go.AddComponent<ModelRenderer>();
		_upper.Enabled = false;
		// (a corpse made from a split body starts with its legs model)
		_split = _renderer.Model is { } m && LegsModels.Contains( m );
	}

	protected override void OnDestroy()
	{
		_upper?.GameObject?.Destroy();
	}

	const int LegsWalkCr = 13, LegsWalk = 14, LegsRun = PlayerAnimations.LegsRun, LegsBack = 16, LegsJump = 18, LegsLand = 19,
		LegsJumpB = 20, LegsLandB = 21, LegsIdle = PlayerAnimations.LegsIdle, LegsTurn = 24;
	const int TorsoAttack = PlayerAnimations.TorsoAttack, TorsoStand = PlayerAnimations.TorsoStand;

	/// <summary>cg_players.c movementOffsets, by PM movementDir (0 forward, 2 left, 4 back, 6 right).</summary>
	static readonly float[] MovementOffsets = [0, 22, 45, -22, 0, 22, -45, -22];

	protected override void OnUpdate()
	{
		var game = GameData.Find( Game );
		if ( game is null || !_renderer.IsValid() || Time.Delta <= 0 ) return;
		_anims ??= PlayerAnimations.Parse( game.Fs.ReadText( $"{Folder}/animation.cfg" ) );
		if ( _anims.Anims.Count <= LegsIdle ) return;
		float now = Time.Now;

		// velocity: the bot's own (its route speed, nothing from a mover it rides); else the drawn motion, smoothed
		// like cg_players (a player wearing a Q3 body, a corpse)
		var delta = WorldPosition - _last;
		_last = WorldPosition;
		var raw = delta.Length > U( 400 ) ? Vector3.Zero : delta / Time.Delta;
		if ( Components.Get<Bot>() is { } bot ) _velocity = bot.Alive ? bot.Velocity : Vector3.Zero;
		else _velocity = Vector3.Lerp( _velocity, raw, Math.Min( 1, Time.Delta * 12 ) );
		float speed = _velocity.WithZ( 0 ).Length;
		bool moving = speed > U( 30 );

		// PM movementDir: where it travels against where it looks
		float view = WorldRotation.Yaw();
		int dir = 0;
		if ( moving )
		{
			float rel = MathX.DeltaDegrees( view, Rotation.LookAt( _velocity.WithZ( 0 ).Normal ).Yaw() );
			dir = rel switch
			{
				>= -22.5f and < 22.5f => 0,
				>= 22.5f and < 67.5f => 1,
				>= 67.5f and < 112.5f => 2,
				>= 112.5f and < 157.5f => 3,
				>= -67.5f and < -22.5f => 7,
				>= -112.5f and < -67.5f => 6,
				>= -157.5f and < -112.5f => 5,
				_ => 4
			};
		}
		bool back = moving && dir is 3 or 4 or 5;
		bool dead = _death >= 0;

		// the legs and torso animations (PM_Animate / PM_Footsteps choices)
		int legsAnim, torsoAnim;
		bool restart = false;
		if ( dead ) legsAnim = torsoAnim = _death + 1 < _anims.Anims.Count ? _death : 0;
		else
		{
			// in the air the legs play the jump once and hold it; on landing the landing plays once
			// a bot says whether it is off the ground: on stairs its height jumps a step per tick, which read as a jump
			bool falling = Components.Get<Bot>() is { } self ? self.InAir : _velocity.z < U( -250 ) || (_velocity.z > U( 150 ) && moving);
			if ( falling ) { if ( !_air ) { _air = true; _airBack = back; restart = true; } }
			else if ( _air ) { _air = false; _landAt = now; restart = true; }
			if ( _air ) legsAnim = Has( _airBack ? LegsJumpB : LegsJump ) ? (_airBack ? LegsJumpB : LegsJump) : LegsRun;
			else if ( now - _landAt < 0.3f && Has( LegsLand ) ) legsAnim = back && Has( LegsLandB ) ? LegsLandB : LegsLand;
			else if ( !moving ) legsAnim = _legsYawing && Has( LegsTurn ) ? LegsTurn : LegsIdle;
			else if ( back && Has( LegsBack ) ) legsAnim = LegsBack;
			else legsAnim = speed < U( 160 ) && Has( LegsWalk ) ? LegsWalk : LegsRun;
			torsoAnim = _attackDone ? TorsoStand : TorsoAttack;
		}
		// (an animation starts over when it changes, and the jump and landing when they come again)
		if ( legsAnim != _legsAnim || restart )
		{
			_legsAnim = legsAnim; _legsStart = now;
			_legsFrom = _legsCur;
		}
		if ( torsoAnim != _torsoAnim || (torsoAnim == TorsoAttack && _shots != _shotsShown) )
		{
			_torsoAnim = torsoAnim; _torsoStart = now; _shotsShown = _shots;
			_torsoFrom = _torsoCur;
		}

		var legs = RunLerp( _legsAnim, now - _legsStart, _legsFrom, ref _legsCur, dead || legsAnim is LegsJump or LegsJumpB or LegsLand or LegsLandB );
		var torso = RunLerp( _torsoAnim, now - _torsoStart, _torsoFrom, ref _torsoCur, dead );

		// CG_PlayerAngles: legs and torso swing towards the look, the legs offset towards the travel
		if ( dead ) { _legsYaw = _torsoYaw = view; }
		else
		{
			if ( legsAnim != LegsIdle || torsoAnim != TorsoStand ) _legsYawing = _torsoYawing = true;
			float ms = Time.Delta * 1000;
			_torsoYaw = Swing( view + 0.25f * MovementOffsets[dir], 25, 90, 0.3f, _torsoYaw, ref _torsoYawing, ms );
			_legsYaw = Swing( view + MovementOffsets[dir], 40, 90, 0.3f, _legsYaw, ref _legsYawing, ms );
		}

		var held = dead ? null : Held;
		_path ??= $"{Game}/{Folder}";
		var legsModel = Legs( game, legs );
		var torsoModel = Torso( game, torso, held );

		if ( !_split )
		{
			// the assembled model stays until both halves of a pose are ready
			if ( legsModel.Model is null || torsoModel is null ) return;
			_split = true;
		}
		if ( legsModel.Model is { } lm && !lm.IsError && _renderer.Model != lm ) Swap( _renderer, lm );
		if ( torsoModel is { } tm && !tm.IsError && _upper.Model != tm ) Swap( _upper, tm );
		if ( legsModel.Model is not null ) _tag = legsModel.Tag;

		// the legs' turn on the drawn legs, the torso on their tag, turned the rest of the way to the torso's yaw
		var body = _renderer.GameObject;
		if ( body != GameObject ) body.LocalRotation = Rotation.FromYaw( MathX.DeltaDegrees( view, _legsYaw ) );
		var upper = _upper.GameObject;
		if ( _tag is { } tag )
		{
			upper.LocalPosition = tag.Origin;
			upper.LocalRotation = Convert3.R( tag.Axis ) * Rotation.FromYaw( MathX.DeltaDegrees( _legsYaw, _torsoYaw ) );
		}
		_upper.Enabled = _renderer.Enabled && _renderer.Active && _upper.Model is not null;
	}

	/// <summary>When each frame model was built: a new one is drawn for the first time behind the shown one.</summary>
	static readonly Dictionary<Model, float> Born = new();
	readonly Dictionary<ModelRenderer, ModelRenderer> _warm = new();

	void Swap( ModelRenderer r, Model m )
	{
		// a frame model just built has materials that are not ready on its first frames drawn: shown at once, the body
		// flashed see-through as it changed animation. Draw it a few frames on a second renderer in the same place
		// (under the old one) and only then switch
		if ( m is not null && r.Model is not null && Born.TryGetValue( m, out var born ) && Time.Now - born < 0.1f )
		{
			var warm = Warm( r );
			// the model it drew last frame has been on screen once: it is the one shown now, one frame late, so the
			// body never stays behind on an old pose while every frame of a new animation is still new
			if ( warm.Model is not null && warm.Model != m && warm.Enabled )
			{
				r.Model = warm.Model;
				if ( !string.IsNullOrEmpty( _skin ) ) r.MaterialGroup = _skin;
			}
			warm.Model = m;
			if ( !string.IsNullOrEmpty( _skin ) ) warm.MaterialGroup = _skin;
			warm.Enabled = r.Enabled;
			return;
		}
		// every frame has its own materials: keep the skin choice (the one it started with, not one read back)
		r.Model = m;
		if ( !string.IsNullOrEmpty( _skin ) ) r.MaterialGroup = _skin;
		if ( _warm.TryGetValue( r, out var w ) && w.IsValid() ) w.Enabled = false;
	}

	ModelRenderer Warm( ModelRenderer r )
	{
		if ( _warm.TryGetValue( r, out var w ) && w.IsValid() ) return w;
		var go = new GameObject( r.GameObject, true, "Warm" ) { Flags = GameObjectFlags.NotSaved };
		return _warm[r] = go.AddComponent<ModelRenderer>();
	}

	bool Has( int anim ) => anim < _anims.Anims.Count && _anims.Anims[anim].Count > 0;

	int _legsAnim = -1, _torsoAnim = -1, _legsCur = -1, _torsoCur = -1, _legsFrom = -1, _torsoFrom = -1;
	float _legsStart, _torsoStart, _landAt = -99;
	bool _air, _airBack;
	float _legsYaw, _torsoYaw;
	bool _legsYawing, _torsoYawing;
	ModelTag? _tag;

	/// <summary>CG_SwingAngles: speed in degrees a millisecond.</summary>
	static float Swing( float dest, float swingTolerance, float clampTolerance, float speed, float angle, ref bool swinging, float ms )
	{
		if ( !swinging && Math.Abs( MathX.DeltaDegrees( dest, angle ) ) > swingTolerance ) swinging = true;
		if ( swinging )
		{
			float swing = MathX.DeltaDegrees( angle, dest );
			float scale = Math.Abs( swing );
			scale = scale < swingTolerance * 0.5f ? 0.5f : scale < swingTolerance ? 1 : 2;
			float move = ms * scale * speed;
			if ( move >= Math.Abs( swing ) ) { move = Math.Abs( swing ); swinging = false; }
			angle += Math.Sign( swing ) * move;
		}
		float left = MathX.DeltaDegrees( angle, dest );
		if ( left > clampTolerance ) angle = dest - (clampTolerance - 1);
		else if ( left < -clampTolerance ) angle = dest + (clampTolerance - 1);
		return angle;
	}

	/// <summary>
	/// CG_RunLerpFrame: the frame pair and the sub-frame step between them, at the animation's own rate from its start;
	/// the first frame of a new animation is blended in from the last one shown.
	/// </summary>
	(int F, int N, int Q) RunLerp( int index, float seconds, int from, ref int current, bool once )
	{
		var a = _anims.Anims[Math.Clamp( index, 0, _anims.Anims.Count - 1 )];
		int count = Math.Max( 1, a.Count );
		float at = Math.Max( 0, seconds ) * Math.Max( 1, a.Fps );
		int i = (int)at;
		int q = (int)((at - i) * Steps);
		int Map( int n )
		{
			if ( n < count ) return a.First + n;
			if ( once || a.Loop <= 0 ) return a.First + count - 1;
			return a.First + (n - count) % a.Loop + (count - a.Loop);
		}
		int f0, f1;
		if ( i == 0 ) { f1 = Map( 0 ); f0 = from >= 0 ? from : f1; }
		else { f0 = Map( i - 1 ); f1 = Map( i ); }
		current = f1;
		if ( f0 == f1 ) q = 0;
		return (f0, f1, q);
	}

	static bool Spend()
	{
		if ( _stamp != Time.Now ) { _stamp = Time.Now; _built = 0; }
		if ( _built >= Budget ) return false;
		_built++;
		return true;
	}

	/// <summary>Keyed by the frame pair: frame * 4096 + next, then the step.</summary>
	static int Key( (int F, int N, int Q) p ) => p.Q == 0 ? p.F * 4096 * Steps + p.F * Steps : (p.F * 4096 + p.N) * Steps + p.Q;

	(Model Model, ModelTag? Tag) Legs( GameData game, (int F, int N, int Q) p )
	{
		var key = (_path, Key( p ));
		if ( LegsFrames.TryGetValue( key, out var hit ) && hit.Model.IsValid() ) return hit;
		if ( !Spend() ) return default;
		var watch = System.Diagnostics.Stopwatch.StartNew();
		var model = PlayerModelLoader.BuildPart( game, Folder, ".md3", false, p.F, p.N, p.Q / (float)Steps,
			$"{_path}/l{p.F}_{p.N}.{p.Q}.vmdl", null, out var tag );
		Count( watch );
		if ( model is null || model.IsError ) return default;
		LegsModels.Add( model );
		Born[model] = Time.Now;
		return LegsFrames[key] = (model, tag);
	}

	Model Torso( GameData game, (int F, int N, int Q) p, string held )
	{
		var key = (_path, Key( p ), held);
		if ( TorsoFrames.TryGetValue( key, out var hit ) && hit.IsValid() ) return hit;
		if ( !Spend() ) return null;
		var watch = System.Diagnostics.Stopwatch.StartNew();
		var model = PlayerModelLoader.BuildPart( game, Folder, ".md3", true, p.F, p.N, p.Q / (float)Steps,
			$"{_path}/t{p.F}_{p.N}.{p.Q}_{(held is null ? "" : PathUtil.StripExtension( PathUtil.FileName( held ) ))}.vmdl", held, out _ );
		Count( watch );
		if ( model is null || model.IsError ) return null;
		Born[model] = Time.Now;
		return TorsoFrames[key] = model;
	}

	static void Count( System.Diagnostics.Stopwatch watch )
	{
		Built++;
		BuiltMs += watch.Elapsed.TotalMilliseconds;
	}
}
