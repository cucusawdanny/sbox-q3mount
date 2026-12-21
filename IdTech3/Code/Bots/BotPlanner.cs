using static IdTech3.Q3Scale;
using IdTech3.Formats;

namespace IdTech3;

/// <summary>A place on the map where an item sits.</summary>
public record struct BotGoal( string ClassName, Vector3 Position );

/// <summary>One stretch of a route: how to move, and where it ends (player origin).</summary>
public record struct BotStep( AasTravel Travel, Vector3 To, int Time );

/// <summary>
/// Decides which item a bot goes for next: the one with the best preference weight for the time
/// it takes to get there. Holds what the bot has picked up and which spots are still empty.
/// </summary>
public sealed class BotPlanner
{
	/// <summary>Seconds of travel that halve an item's appeal.</summary>
	const float HalfAppeal = 4f;

	readonly IBotRouter _router;
	readonly IReadOnlyList<BotGoal> _goals;
	readonly BotScript _weights;
	readonly Dictionary<int, string> _slots = new();
	readonly Func<string, int> _have;
	readonly Func<int, bool> _available;
	readonly Dictionary<int, float> _skipUntil = new();

	/// <param name="weights">The bot's item weight script (NAME_i.c).</param>
	/// <param name="have">How much of an INVENTORY_ entry the bot holds.</param>
	/// <param name="available">Whether the goal's item is there to be taken.</param>
	public BotPlanner( IBotRouter router, IReadOnlyList<BotGoal> goals, BotScript weights, Func<string, int> have, Func<int, bool> available )
	{
		_router = router;
		_goals = goals;
		_weights = weights;
		_have = have;
		_available = available;
		foreach ( var (name, value) in weights.Constants )
		{
			if ( name.StartsWith( "INVENTORY_" ) && float.TryParse( value.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var slot ) )
				_slots[(int)slot] = name;
		}
	}

	int Have( int slot ) => _slots.TryGetValue( slot, out var name ) ? _have( name ) : 0;

	public float Appeal( string className ) =>
		_weights.Weights.TryGetValue( className, out var w ) ? w.Evaluate( Have ) : 0;

	/// <summary>Seconds until a goal's item is back (0 when there). Lets a bot wait at a big item.</summary>
	public Func<int, float> Eta { get; set; }

	/// <summary>Items worth waiting for: mega health, body armour, powerups.</summary>
	static bool Worth( string name ) =>
		name is "item_health_mega" or "item_armor_body" or "item_quad" or "item_haste" or "item_regen" or "item_invis" or "item_flight";

	/// <summary>Whether the bot can rocket jump right now.</summary>
	public Func<bool> Tricks { get; set; }

	/// <summary>Pick the next item. Null when nothing is worth walking to or reachable.</summary>
	public (int Goal, List<BotStep> Steps)? Choose( Vector3 origin, float now )
	{
		// rank by straight-line distance first, then route only to the best few
		var ranked = Enumerable.Range( 0, _goals.Count )
			.Where( i => _skipUntil.GetValueOrDefault( i ) <= now && (_available( i ) || Soon( i )) && (_goals[i].Position - origin).Length > U( 48 ) )
			.Select( i => (Index: i, Appeal: Appeal( _goals[i].ClassName )) )
			.Where( c => c.Appeal > 0 )
			.OrderByDescending( c => c.Appeal / (1 + (_goals[c.Index].Position - origin).Length / (U( 320 ) * HalfAppeal)) )
			.Take( 12 );

		(int Goal, List<BotStep> Steps)? best = null;
		float bestScore = 0;
		foreach ( var (index, appeal) in ranked )
		{
			if ( _router.Route( origin, _goals[index].Position, Tricks?.Invoke() == true ) is not { } path ) continue;
			var (steps, seconds) = path;

			// an item that is not back yet: only worth the trip if it returns about when the bot gets there
			float wait = _available( index ) ? 0 : Eta( index ) - seconds;
			if ( wait > 8 ) continue;
			// the game's long-term goal choice: weight over travel time
			float score = appeal / MathF.Max( 0.25f, seconds + MathF.Max( 0, wait ) );
			if ( score <= bestScore ) continue;
			bestScore = score;
			best = (index, steps);
		}
		return best;
	}

	/// <summary>The best item that is there now within this many seconds of travel, other than the current goal.</summary>
	public (int Goal, List<BotStep> Steps)? Nearby( Vector3 origin, float now, float seconds, int current )
	{
		(int Goal, List<BotStep> Steps)? best = null;
		float bestScore = 0;
		float reach = seconds * U( 320 ) * 1.2f;
		for ( int i = 0; i < _goals.Count; i++ )
		{
			if ( i == current || !_available( i ) || _skipUntil.GetValueOrDefault( i ) > now ) continue;
			float straight = (_goals[i].Position - origin).Length;
			if ( straight > reach || straight < U( 24 ) ) continue;
			float appeal = Appeal( _goals[i].ClassName );
			if ( appeal <= 0 ) continue;
			if ( _router.Route( origin, _goals[i].Position, false ) is not { } path || path.Seconds > seconds ) continue;
			float score = appeal / MathF.Max( 0.25f, path.Seconds );
			if ( score <= bestScore ) continue;
			bestScore = score;
			best = (i, path.Steps);
		}
		return best;
	}

	/// <summary>The bot is at a big item that returns within seconds.</summary>
	public bool WaitingAt( int goal, Vector3 origin ) =>
		Eta is not null && goal < _goals.Count && Worth( _goals[goal].ClassName ) && !_available( goal ) && Eta( goal ) < 12 && (_goals[goal].Position - origin).Length < U( 64 );

	bool Soon( int goal ) => Eta is not null && Worth( _goals[goal].ClassName ) && Eta( goal ) < 25;

	/// <summary>Leave a spot alone for a while, e.g. one the bot failed to reach.</summary>
	public void Skip( int goal, float until ) => _skipUntil[goal] = until;
}
