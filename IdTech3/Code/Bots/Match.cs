using static IdTech3.Q3Scale;
namespace IdTech3;

public enum Q3Mode { Deathmatch, TeamDeathmatch, CaptureTheFlag }

/// <summary>
/// The rules of a game: scores, limits, flags, the kill messages and what the bots say.
/// Appears by itself when the first bot needs it; change <see cref="Mode"/> to play teams.
/// </summary>
[Title( "idTech3 Match" ), Category( "idTech3" ), Icon( "emoji_events" )]
public sealed partial class Q3Match : Component, IQ3Match
{
	public const int Red = 1, Blue = 2;
	const float FlagReturn = 30, Restart = 10, FeedSeconds = 6;

	[Property] public Q3Mode Mode { get; set; }
	[Property] public int FragLimit { get; set; } = 20;
	[Property] public int CaptureLimit { get; set; } = 8;

	public int RedScore { get; private set; }
	public int BlueScore { get; private set; }
	/// <summary>Who won, while the next round is waiting to start.</summary>
	public string Winner { get; private set; }

	/// <summary>The latest kill messages and chat, newest last.</summary>
	public IReadOnlyList<string> Feed => _feed.Select( f => f.Text ).ToList();

	public sealed class Flag
	{
		public int Team;
		public ItemSpot Home;
		public Bot Carrier;
		/// <summary>Where it lies when it has been dropped.</summary>
		public Vector3? Dropped;
		public TimeUntil Returns;
		public bool AtHome => !Carrier.IsValid() && Dropped is null;
		public Vector3 Position => Carrier.IsValid() ? Carrier.WorldPosition : Dropped ?? Home.WorldPosition;
	}

	public readonly List<Flag> Flags = [];

	readonly List<(string Text, float Until)> _feed = [];
	TimeUntil _restart;

	public static Q3Match For( Scene scene ) =>
		scene.GetAllComponents<Q3Match>().FirstOrDefault() ?? new GameObject( scene, true, "match" ).AddComponent<Q3Match>();

	public bool Teams => Mode != Q3Mode.Deathmatch;

	public Flag FlagOf( int team )
	{
		if ( Flags.Count == 0 )
		{
			foreach ( var spot in Registry<ItemSpot>.All )
			{
				if ( spot.ClassName == "team_ctf_redflag" ) Flags.Add( new Flag { Team = Red, Home = spot } );
				if ( spot.ClassName == "team_ctf_blueflag" ) Flags.Add( new Flag { Team = Blue, Home = spot } );
			}
		}
		return Flags.FirstOrDefault( f => f.Team == team );
	}

	/// <summary>The team with fewer members.</summary>
	public int Balance() =>
		Registry<Bot>.All.Count( b => b.Team == Red ) <= Registry<Bot>.All.Count( b => b.Team == Blue ) ? Red : Blue;

	public void Say( string line )
	{
		_feed.Add( (line, Time.Now + FeedSeconds) );
		if ( _feed.Count > 6 ) _feed.RemoveAt( 0 );
		Log.Info( $"[q3] {line}" );
	}

	/// <summary>A bot died: score it, tell everyone, and drop any flag it carried.</summary>
	public void Killed( Bot victim, GameObject attacker, string weapon )
	{
		var killer = attacker?.GetComponent<Bot>();
		if ( killer is null && attacker.IsValid() && attacker.GetComponentInChildren<PlayerController>() is not null )
		{
			Say( $"{victim.DisplayName} was fragged by a player" );
		}
		else if ( killer is null || killer == victim )
		{
			victim.Score--;
			Say( $"{victim.DisplayName} died" );
			victim.Chat( "death_suicide", victim.DisplayName );
		}
		else
		{
			killer.Score++;
			killer.Fragged();
			if ( weapon == Arsenal.Gauntlet.Name ) killer.Reward( "humiliation" );
			if ( Mode == Q3Mode.TeamDeathmatch ) Point( killer.Team, 1 );
			Say( $"{killer.DisplayName} fragged {victim.DisplayName}" + (weapon is null ? "" : $" ({weapon})") );
			// the chat files have their own lines for a gauntlet, rail or BFG frag
			var by = weapon == Arsenal.Gauntlet.Name ? "gauntlet" : weapon == "Railgun" ? "rail" : weapon == "BFG10K" ? "bfg" : null;
			killer.Chat( by is "gauntlet" or "rail" ? $"kill_{by}" : "kill_insult", victim.DisplayName );
			victim.Chat( by is null ? "death_insult" : $"death_{by}", killer.DisplayName );
		}

		foreach ( var flag in Flags.Where( f => f.Carrier == victim ) )
		{
			flag.Carrier = null;
			flag.Dropped = victim.WorldPosition;
			flag.Returns = FlagReturn;
			Say( $"The {Name( flag.Team )} flag was dropped" );
		}

		if ( Mode == Q3Mode.Deathmatch && killer is not null && killer.Score >= (Q3Settings.FragLimit >= 0 ? Q3Settings.FragLimit : FragLimit) ) Win( killer.DisplayName );
	}

	static string Name( int team ) => team == Red ? "red" : "blue";

	void Point( int team, int amount )
	{
		if ( team == Red ) RedScore += amount;
		if ( team == Blue ) BlueScore += amount;
		int limit = Mode == Q3Mode.CaptureTheFlag ? (Q3Settings.CaptureLimit >= 0 ? Q3Settings.CaptureLimit : CaptureLimit) : (Q3Settings.FragLimit >= 0 ? Q3Settings.FragLimit : FragLimit);
		if ( RedScore >= limit ) Win( "Red team" );
		if ( BlueScore >= limit ) Win( "Blue team" );
	}

	void Win( string who )
	{
		if ( Winner is not null ) return;
		Winner = who;
		_restart = Restart;
		Say( $"{who} wins the match" );
		foreach ( var bot in Registry<Bot>.All )
		{
			bool won = who == bot.DisplayName || (Teams && who.StartsWith( Name( bot.Team ), StringComparison.OrdinalIgnoreCase ));
			bot.Chat( won ? "level_end_victory" : "level_end_lose", who );
		}
	}

	protected override void OnFixedUpdate()
	{
		if ( Winner is not null && _restart )
		{
			Winner = null;
			RedScore = BlueScore = 0;
			foreach ( var bot in Registry<Bot>.All ) bot.Score = 0;
			foreach ( var flag in Flags ) Return( flag );
		}

		if ( Mode != Q3Mode.CaptureTheFlag || FlagOf( Red ) is null ) return;

		var bots = Registry<Bot>.All.Where( b => b.Alive && b.Team != 0 ).ToArray();
		foreach ( var flag in Flags )
		{
			if ( flag.Dropped is not null && flag.Returns )
			{
				Return( flag );
				Say( $"The {Name( flag.Team )} flag returned" );
			}
			if ( flag.Carrier.IsValid() ) continue;

			foreach ( var bot in bots )
			{
				if ( (bot.WorldPosition - flag.Position).WithZ( 0 ).Length > U( 40 ) || MathF.Abs( bot.WorldPosition.z - flag.Position.z ) > U( 64 ) ) continue;

				if ( bot.Team != flag.Team )
				{
					flag.Carrier = bot;
					flag.Dropped = null;
					flag.Home.Show( false );
					Say( $"{bot.DisplayName} took the {Name( flag.Team )} flag" );
					break;
				}
				if ( flag.Dropped is not null )
				{
					Return( flag );
					Say( $"{bot.DisplayName} returned the {Name( flag.Team )} flag" );
					break;
				}
				// standing on its own flag with the other one in hand
				if ( Flags.FirstOrDefault( f => f.Carrier == bot ) is { } taken )
				{
					Return( taken );
					bot.Score += 5;
					Say( $"{bot.DisplayName} captured the {Name( taken.Team )} flag" );
					Point( bot.Team, 1 );
					break;
				}
			}
		}
	}

	static void Return( Flag flag )
	{
		flag.Carrier = null;
		flag.Dropped = null;
		flag.Home.Show( true );
	}

	protected override void OnUpdate()
	{
		_feed.RemoveAll( f => f.Until < Time.Now );
		if ( !Scene.Camera.IsValid() ) return;

		float y = 40;
		var score = Mode == Q3Mode.Deathmatch
			? string.Join( "   ", Registry<Bot>.All.OrderByDescending( b => b.Score ).Take( 4 ).Select( b => $"{b.DisplayName} {b.Score}" ) )
			: $"Red {RedScore}   Blue {BlueScore}";
		DebugOverlay.ScreenText( new Vector2( Screen.Width * 0.5f, y ), Winner is null ? score : $"{Winner} wins", 20 );

		foreach ( var (text, _) in _feed )
			DebugOverlay.ScreenText( new Vector2( Screen.Width * 0.5f, y += 24 ), text, 14 );
	}
}
