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

	readonly AasFile _aas;
	readonly IReadOnlyList<BotGoal> _goals;
	readonly BotScript _weights;
	readonly Vector3[] _stand;
	readonly Dictionary<string, BotInfo> _items = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<int, int> _inventory = new();
	readonly Dictionary<int, float> _readyAt = new();

	/// <param name="weights">The bot's item weight script (NAME_i.c).</param>
	/// <param name="items">botfiles/items.c.</param>
	public BotPlanner( AasFile aas, IReadOnlyList<BotGoal> goals, BotScript weights, BotScript items )
	{
		_aas = aas;
		_goals = goals;
		_weights = weights;
		_stand = goals.Select( g => StandingPoint( aas, g.Position ) ).ToArray();
		foreach ( var info in items.Infos )
		{
			if ( info.Kind == "iteminfo" && info.Name is not null ) _items[info.Name] = info;
		}

		if ( weights.Constants.TryGetValue( "INVENTORY_HEALTH", out var health ) ) _inventory[(int)health] = 100;
	}

	/// <summary>
	/// Items rest below a player's origin and spawn points hang above it, so look both ways for the
	/// nearest point in an area that leads somewhere.
	/// </summary>
	static Vector3 StandingPoint( AasFile aas, Vector3 item )
	{
		Vector3? any = null;
		for ( int step = 0; step <= 32; step++ )
		{
			// 0, +4, -4, +8, -8 ... 64 either way
			var point = item + Vector3.Up * ((step + 1) / 2 * (step % 2 == 1 ? 4 : -4));
			int area = aas.AreaAt( point );
			if ( area == 0 ) continue;
			if ( aas.Areas[area].ReachCount > 0 ) return point;
			any ??= point;
		}
		return any ?? item;
	}

	int Have( int slot ) => _inventory.GetValueOrDefault( slot );

	public float Appeal( string className ) =>
		_weights.Weights.TryGetValue( className, out var w ) ? w.Evaluate( Have ) : 0;

	/// <summary>Pick the next item. Null when nothing is worth walking to or reachable.</summary>
	public (int Goal, List<BotStep> Steps)? Choose( Vector3 origin, float now )
	{
		origin = StandingPoint( _aas, origin );

		if ( Entry( origin ) is not { } start ) return null;
		Vector3? entry = start == origin ? null : start;
		origin = start;

		// rank by straight-line distance first, then route only to the best few
		var ranked = Enumerable.Range( 0, _goals.Count )
			.Where( i => _readyAt.GetValueOrDefault( i ) <= now && (_goals[i].Position - origin).Length > 48 )
			.Select( i => (Index: i, Appeal: Appeal( _goals[i].ClassName )) )
			.Where( c => c.Appeal > 0 )
			.OrderByDescending( c => c.Appeal / (1 + (_goals[c.Index].Position - origin).Length / (320 * HalfAppeal)) )
			.Take( 12 );

		(int Goal, List<BotStep> Steps)? best = null;
		float bestScore = 0;
		foreach ( var (index, appeal) in ranked )
		{
			if ( Path( origin, _stand[index] ) is not { } path ) continue;
			var (steps, seconds) = path;
			if ( entry is { } first ) steps.Insert( 0, new BotStep( AasTravel.Walk, first, 0 ) );

			float score = appeal / (1 + seconds / HalfAppeal);
			if ( score <= bestScore ) continue;
			bestScore = score;
			best = (index, steps);
		}
		return best;
	}

	/// <summary>The steps from one navigable point to another and the seconds they take, or null.</summary>
	(List<BotStep> Steps, float Seconds)? Path( Vector3 origin, Vector3 to )
	{
		var route = AasRoute.Find( _aas, origin, to );
		if ( route is null ) return null;

		var steps = new List<BotStep>();
		var at = origin;
		float seconds = 0;
		foreach ( var r in route )
		{
			seconds += (r.Start - at).Length / 320 + r.Time / 100f;
			steps.Add( new BotStep( AasTravel.Walk, r.Start, 0 ) );
			steps.Add( new BotStep( r.Travel, r.End, r.Time ) );
			at = r.End;
		}
		seconds += (to - at).Length / 320;
		steps.Add( new BotStep( AasTravel.Walk, to, 0 ) );
		return (steps, seconds);
	}

	/// <summary>
	/// Where a route can begin. Some spots lead nowhere in the navigation data: walk over to the
	/// closest area that does.
	/// </summary>
	Vector3? Entry( Vector3 origin )
	{
		int area = _aas.AreaAt( origin );
		if ( area != 0 && _aas.Areas[area].ReachCount > 0 ) return origin;
		return _aas.Areas.Where( a => a.ReachCount > 0 && (a.Center - origin).Length < 384 )
			.OrderBy( a => (a.Center - origin).LengthSquared ).Select( a => (Vector3?)a.Center ).FirstOrDefault();
	}

	/// <summary>A route to any place on the map (an item, a flag, a team mate).</summary>
	public (List<BotStep> Steps, float Seconds)? RouteTo( Vector3 origin, Vector3 to )
	{
		origin = StandingPoint( _aas, origin );
		if ( Entry( origin ) is not { } start ) return null;
		to = StandingPoint( _aas, to );
		if ( Path( start, to ) is not { } path ) return null;
		if ( start != origin ) path.Steps.Insert( 0, new BotStep( AasTravel.Walk, start, 0 ) );
		return path;
	}

	/// <summary>Leave a spot alone for a while, e.g. one the bot failed to reach.</summary>
	public void Skip( int goal, float until ) => _readyAt[goal] = until;

	/// <summary>The bot reached a spot: note what it got and when the item returns.</summary>
	public void Take( int goal, float now )
	{
		var className = _goals[goal].ClassName;
		float respawn = 30;
		if ( _items.TryGetValue( className, out var info ) )
		{
			if ( Number( info, "respawntime" ) is > 0 and var seconds ) respawn = seconds;
			int slot = (int)Number( info, "index" );
			if ( slot > 0 )
			{
				_inventory[slot] = Math.Min( 200, className switch
				{
					_ when className.StartsWith( "weapon_" ) => 1,
					"item_health_small" or "item_armor_shard" => Have( slot ) + 5,
					_ when className.StartsWith( "ammo_" ) => Have( slot ) + 20,
					"item_health" => Have( slot ) + 25,
					_ when className.StartsWith( "item_health" ) || className.StartsWith( "item_armor" ) => Have( slot ) + 50,
					_ => 1
				} );
			}
		}
		_readyAt[goal] = now + respawn;
	}

	static float Number( BotInfo info, string key ) =>
		info.Fields.TryGetValue( key, out var text ) && float.TryParse( text, System.Globalization.CultureInfo.InvariantCulture, out var v ) ? v : 0;
}
