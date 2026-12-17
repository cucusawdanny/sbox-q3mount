using IdTech3.Formats;

namespace IdTech3;

/// <summary>
/// Plays a player model's own vertex animation by swapping in one model per frame,
/// built from the MD3 files when first needed and shared between bots.
/// </summary>
[Title( "idTech3 Bot Animator" ), Category( "idTech3" ), Icon( "animation" )]
public sealed class BotAnimator : Component
{
	[Property] public string Game { get; set; }
	/// <summary>For example "models/players/sarge".</summary>
	[Property] public string Folder { get; set; }

	static readonly Dictionary<(string, int, int, string), Model> Frames = new();

	/// <summary>Frame models built, and the time spent building them (for tests).</summary>
	static float _stamp = -1;
	static int _built;

	/// <summary>Poses per animation frame: the md3 frames are 15 to 20 a second, and shown as they are they step like Quake 1.</summary>
	const int Steps = 3;
	public static int Built;
	public static double BuiltMs;

	PlayerAnimations _anims;
	string _path;
	ModelRenderer _renderer;
	Vector3 _last;
	float _time;
	TimeUntil _attackDone;

	public void Attack() => _attackDone = 0.2f;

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

	protected override void OnStart()
	{
		_renderer = GetComponentInChildren<ModelRenderer>();
		_last = WorldPosition;
	}

	protected override void OnUpdate()
	{
		var game = GameData.Find( Game );
		if ( game is null || !_renderer.IsValid() || Time.Delta <= 0 ) return;
		_anims ??= PlayerAnimations.Parse( game.Fs.ReadText( $"{Folder}/animation.cfg" ) );
		if ( _anims.Anims.Count <= PlayerAnimations.LegsIdle ) return;

		// position only changes on physics ticks, which are fewer than frames: measure over a tenth of a second,
		// or the speed reads zero on most frames and the legs flicker between running and standing
		_window += Time.Delta;
		if ( _window >= 0.1f )
		{
			var moved = WorldPosition - _last;
			_speed = moved.WithZ( 0 ).Length / _window;
			_heading = moved.WithZ( 0 );
			_rise = moved.z / _window;
			_last = WorldPosition;
			_window = 0;
		}
		bool moving = _speed > 40;

		// Q3 legs follow where the body travels, not where it looks: strafing and backing up turn the legs, and
		// walking backwards plays the backward cycle. One mesh here, so the whole body takes a share of the turn.
		bool back = false;
		float want = 0;
		if ( moving && _heading.LengthSquared > 1 )
		{
			float rel = MathX.DeltaDegrees( WorldRotation.Yaw(), Rotation.LookAt( _heading.Normal ).Yaw() );
			int dir = rel switch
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
			back = dir is 3 or 4 or 5;
			want = DirectionOffsets[dir] * (back ? -1 : 1);
		}
		_offset = MathX.Approach( _offset, want, 400 * Time.Delta );
		if ( _renderer.GameObject != GameObject ) _renderer.GameObject.LocalRotation = Rotation.FromYaw( _offset * 0.5f );
		float rise = _rise;
		_time += Time.Delta;

		(int F, int N, int Q) legs, torso;
		if ( _death >= 0 )
		{
			legs = torso = Once( _death, _died );
		}
		else
		{
			// in the air the legs play the jump once and hold it; on landing the landing plays once
			bool falling = rise < -250 && _anims.Anims.Count > LegsLand;
			if ( falling ) { _air += Time.Delta; _sinceLand = 99; }
			else if ( _air > 0 ) { _air = 0; _sinceLand = 0; }
			legs = falling ? Once( LegsJump, _air )
				: _sinceLand < 0.25f && _anims.Anims.Count > LegsLand ? Once( LegsLand, _sinceLand )
				: Frame( !moving ? PlayerAnimations.LegsIdle : back && _anims.Anims.Count > LegsBack ? LegsBack : _speed < 160 && _anims.Anims.Count > LegsWalk ? LegsWalk : PlayerAnimations.LegsRun );
			torso = Frame( _attackDone ? PlayerAnimations.TorsoStand : PlayerAnimations.TorsoAttack );
		}

		var held = _death >= 0 ? null : Held;
		var key = (_path ??= $"{Game}/{Folder}", legs.F * Steps + legs.Q, torso.F * Steps + torso.Q, held);
		if ( (!Frames.TryGetValue( key, out var model ) || !model.IsValid()) && _built >= 3 && _stamp == Time.Now )
			return; // one new frame model per update across all bodies: keep the last one a moment instead of hitching
		if ( !Frames.TryGetValue( key, out model ) || !model.IsValid() )
		{
			if ( _stamp != Time.Now ) { _stamp = Time.Now; _built = 0; }
			_built++;
			var watch = System.Diagnostics.Stopwatch.StartNew();
			Frames[key] = model = PlayerModelLoader.Build( game, Folder, ".md3", legs.F, torso.F, $"{Game}/{Folder}/f{legs.F}.{legs.Q}_{torso.F}.{torso.Q}_{(held is null ? "" : PathUtil.StripExtension( PathUtil.FileName( held ) ))}.vmdl", held,
				legs.N, legs.Q / (float)Steps, torso.N, torso.Q / (float)Steps );
			Built++;
			BuiltMs += watch.Elapsed.TotalMilliseconds;
		}
		if ( model is not null && _renderer.Model != model )
		{
			// the new frame has its own materials: keep the skin choice
			var skin = _renderer.MaterialGroup;
			_renderer.Model = model;
			_renderer.MaterialGroup = skin;
		}
	}

	float _window, _speed, _rise, _offset;
	Vector3 _heading;

	static readonly float[] DirectionOffsets = [0, 22, 45, -22, 0, 22, -45, -22];
	const int LegsWalk = 14, LegsBack = 16;

	const int LegsJump = 18, LegsLand = 19;
	float _air;
	TimeSince _sinceLand = 99;

	/// <summary>An animation that plays once and stays on its last frame.</summary>
	(int, int, int) Once( int index, float seconds )
	{
		var a = _anims.Anims[index];
		float at = seconds * Math.Max( 1, a.Fps );
		int i = Math.Min( Math.Max( 0, a.Count - 1 ), (int)at );
		if ( i >= a.Count - 1 ) return (a.First + Math.Max( 0, a.Count - 1 ), a.First + Math.Max( 0, a.Count - 1 ), 0);
		return (a.First + i, a.First + i + 1, (int)((at - i) * Steps));
	}

	/// <summary>A looping animation, with the pose between two frames.</summary>
	(int, int, int) Frame( int index )
	{
		var a = _anims.Anims[index];
		if ( a.Count <= 1 ) return (a.First, a.First, 0);
		float at = _time * Math.Max( 1, a.Fps );
		int i = (int)at;
		return (a.First + i % a.Count, a.First + (i + 1) % a.Count, (int)((at - i) * Steps));
	}
}
