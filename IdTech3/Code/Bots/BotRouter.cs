using static IdTech3.Q3Scale;
using IdTech3.Formats;
using Sandbox.Navigation;

namespace IdTech3;

/// <summary>Finds the way between two places on a map.</summary>
public interface IBotRouter
{
	/// <summary>
	/// The steps between two player origins (or item positions) and the seconds they take.
	/// Null when there is no way.
	/// </summary>
	/// <param name="tricks">The bot can rocket jump.</param>
	(List<BotStep> Steps, float Seconds)? Route( Vector3 from, Vector3 to, bool tricks = false );
}

/// <summary>Routes over the area links of the map's .aas file.</summary>
public sealed class AasRouter( AasFile aas ) : IBotRouter
{
	/// <summary>Places no link may land in (lava, slime, deadly hurt volumes), set by the bots of the scene.</summary>
	public Func<Vector3, bool> Avoid { get; set; }

	bool _viaPad;

	/// <summary>The velocity the jump pad at a place throws a body with, and the gravity it falls under.</summary>
	public Func<Vector3, (Vector3 Velocity, float Gravity)?> PadThrow { get; set; }

	public (List<BotStep> Steps, float Seconds)? Route( Vector3 from, Vector3 to, bool tricks = false )
	{
		var original = to;
		// an item hanging in the air (q3dm17's shards over the void) has no area of its own: the game's bots take it
		// in flight, off the jump pad whose throw passes through it
		// also an item in an area nothing leads into (q3dm17's floating platform): the normal search finds no way there
		if ( (aas.AreaAt( StandingPoint( to ) ) == 0 || !Reachable( to )) && ThrownThrough( to ) is { } pad )
		{
			if ( Route( from, pad.Start, tricks ) is not { } run ) return null;
			run.Steps.Add( new BotStep( AasTravel.JumpPad, pad.End, pad.Time ) );
			return (run.Steps, run.Seconds + pad.Time / 100f);
		}

		from = StandingPoint( from );
		if ( Entry( from ) is not { } start ) return null;
		to = StandingPoint( to );
		var route = AasRoute.Find( aas, start, to, null, Avoid );
		if ( route is null && tricks ) route = AasRoute.Find( aas, start, to, t => t == AasTravel.RocketJump || AasRoute.Basic( t ), Avoid );
		if ( route is null )
		{
			// no way on foot: perhaps a jump pad's flight takes it on the way (its flight passes the item)
			if ( _viaPad || ThrownThrough( original ) is not { } flight ) return null;
			_viaPad = true;
			var walk = Route( from, flight.Start, tricks );
			_viaPad = false;
			if ( walk is not { } way ) return null;
			way.Steps.Add( new BotStep( AasTravel.JumpPad, flight.End, flight.Time ) );
			return (way.Steps, way.Seconds + flight.Time / 100f);
		}

		var steps = new List<BotStep>();
		if ( start != from ) steps.Add( new BotStep( AasTravel.Walk, start, 0 ) );
		var at = start;
		float seconds = 0;
		foreach ( var r in route )
		{
			seconds += (r.Start - at).Length / U( 320 ) + r.Time / 100f;
			steps.Add( new BotStep( AasTravel.Walk, r.Start, 0 ) );
			steps.Add( new BotStep( r.Travel, r.End, r.Time ) );
			at = r.End;
		}
		seconds += (to - at).Length / U( 320 );
		steps.Add( new BotStep( AasTravel.Walk, to, 0 ) );
		return (steps, seconds);
	}

	/// <summary>The jump pad whose flight (as the bots fly it: a 96 unit arc over the straight line) passes the item.</summary>
	/// <summary>Whether the area an item stands in has any link into it at all.</summary>
	bool Reachable( Vector3 item )
	{
		int area = aas.AreaAt( StandingPoint( item ) );
		if ( area <= 0 ) return false;
		foreach ( var r in aas.Reachability ) if ( r.ToArea == area ) return true;
		return false;
	}

	AasReach? ThrownThrough( Vector3 item )
	{
		AasReach? best = null;
		float bestMiss = U( 40 );
		foreach ( var r in aas.Reachability )
		{
			if ( r.Travel != AasTravel.JumpPad ) continue;
			// the pad's real throw when the map has it (a target_position apex): a 96 unit hump over the straight line
			// passed 108 under q3dm17's combat armour, which the real flight goes through
			var thrown = PadThrow?.Invoke( r.Start );
			for ( int i = 1; i < 48; i++ )
			{
				float p = i / 48f;
				Vector3 at;
				if ( thrown is { } t )
				{
					float time = p * 3;
					at = r.Start + t.Velocity * time + Vector3.Down * (0.5f * t.Gravity * time * time);
					if ( at.z < r.End.z - U( 64 ) && time > 0.2f ) break;
				}
				else at = Vector3.Lerp( r.Start, r.End, p ) + Vector3.Up * (U( 96 ) * 4 * p * (1 - p));
				var miss = item - at;
				// as a bot's pickup reach: 36 across, 56 up or down
				if ( MathF.Abs( miss.z ) > U( 56 ) ) continue;
				float across = miss.WithZ( 0 ).Length;
				if ( across < bestMiss ) { bestMiss = across; best = r; }
			}
		}
		return best;
	}

	/// <summary>
	/// Items rest below a player's origin and spawn points hang above it, so look both ways for the
	/// nearest point in an area that leads somewhere.
	/// </summary>
	Vector3 StandingPoint( Vector3 item )
	{
		Vector3? any = null;
		for ( int step = 0; step <= 32; step++ )
		{
			// 0, +4, -4, +8, -8 ... 64 either way
			var point = item + Vector3.Up * U( (step + 1) / 2 * (step % 2 == 1 ? 4 : -4) );
			int area = aas.AreaAt( point );
			if ( area == 0 ) continue;
			if ( aas.Areas[area].ReachCount > 0 ) return point;
			any ??= point;
		}
		// over a dead spot: look to the sides for an area that leads somewhere
		foreach ( var reach in new[] { U( 24 ), U( 48 ) } )
		{
			for ( int i = 0; i < 8; i++ )
			{
				var point = item + Rotation.FromYaw( i * 45 ).Forward * reach + Vector3.Up * U( 24 );
				int area = aas.AreaAt( point );
				if ( area != 0 && aas.Areas[area].ReachCount > 0 ) return point;
			}
		}
		return any ?? item;
	}

	/// <summary>
	/// Where a route can begin. Some spots lead nowhere in the navigation data: walk over to the
	/// closest area that does.
	/// </summary>
	Vector3? Entry( Vector3 origin )
	{
		int area = aas.AreaAt( origin );
		if ( area != 0 && aas.Areas[area].ReachCount > 0 ) return origin;
		return aas.Areas.Where( a => a.ReachCount > 0 && (a.Center - origin).Length < U( 384 ) )
			.OrderBy( a => (a.Center - origin).LengthSquared ).Select( a => (Vector3?)a.Center ).FirstOrDefault();
	}
}

/// <summary>A one-way shortcut the walking mesh cannot see: a jump pad or a teleporter.</summary>
public record struct BotLink( AasTravel Travel, Vector3 From, Vector3 To );

/// <summary>
/// For maps without an .aas file: the navigation mesh s&amp;box generates from their collision, joined
/// up by the map's jump pads and teleporters.
/// </summary>
public sealed class NavMeshRouter : IBotRouter
{
	readonly NavMesh _mesh;
	readonly List<BotLink> _links = [];
	// walking between two links never changes, so each is worked out once
	readonly Dictionary<(Vector3, Vector3), List<Vector3>> _walks = new();

	public NavMeshRouter( Scene scene )
	{
		_mesh = scene.NavMesh;

		foreach ( var teleporter in scene.GetAllComponents<Teleporter>() )
		{
			var at = Centre( teleporter );
			_links.Add( new BotLink( AasTravel.Teleport, at, teleporter.Destination ) );
		}

		foreach ( var pad in scene.GetAllComponents<JumpPad>() )
		{
			var at = Centre( pad );
			if ( !pad.UseTarget ) continue;
			// the target is the top of the arc, so it comes down about as far again beyond it
			var beyond = pad.Target + (pad.Target - at).WithZ( 0 );
			var floor = scene.Trace.Ray( beyond + Vector3.Up * U( 32 ), beyond + Vector3.Down * U( 2048 ) ).Run();
			_links.Add( new BotLink( AasTravel.JumpPad, at, floor.Hit ? floor.HitPosition : pad.Target ) );
		}

		// a lift waits lowered; stepping on takes the rider up by as far as it travels
		foreach ( var plat in scene.GetAllComponents<MoverTrigger>().Where( t => t.Mover.IsValid() && t.Mover.Kind == MoverKind.Plat ) )
		{
			if ( plat.GetComponent<Collider>() is not { } box ) continue;
			var bounds = box.GetWorldBounds();
			var at = bounds.Center.WithZ( bounds.Mins.z );
			_links.Add( new BotLink( AasTravel.Elevator, at, at + Vector3.Up * plat.Mover.Move.Length ) );
		}
	}

	static Vector3 Centre( Component trigger ) =>
		trigger.GetComponent<Collider>() is { } box ? box.GetWorldBounds().Center : trigger.WorldPosition;

	/// <summary>Points to walk through between two places on the floor, or null.</summary>
	List<Vector3> Walk( Vector3 from, Vector3 to )
	{
		if ( _walks.TryGetValue( (from, to), out var known ) ) return known;

		List<Vector3> points = null;
		if ( _mesh.GetClosestPoint( from, U( 96 ) ) is { } start && _mesh.GetClosestPoint( to, U( 96 ) ) is { } end )
		{
			var path = _mesh.CalculatePath( new CalculatePathRequest { Start = start, Target = end } );
			// a partial path stops short of the goal
			if ( path.IsValid && path.Points.Count > 0 && (path.Points[^1].Position - end).Length <= U( 48 ) )
				points = path.Points.Select( p => p.Position ).ToList();
		}
		return _walks[(from, to)] = points;
	}

	static float Seconds( Vector3 from, List<Vector3> points )
	{
		float length = 0;
		foreach ( var p in points )
		{
			length += (p - from).Length;
			from = p;
		}
		return length / U( 320 );
	}

	public (List<BotStep> Steps, float Seconds)? Route( Vector3 from, Vector3 to, bool tricks = false )
	{
		var up = Vector3.Up * Bot.OriginHeight;
		var start = from - up;
		var goal = to - up;

		// shortest way over: walk to a link, ride it, repeat, then walk to the goal (-1)
		var cost = new Dictionary<int, float>();
		var via = new Dictionary<int, (int Previous, List<Vector3> Walk)>();
		var open = new PriorityQueue<int, float>();
		var done = new HashSet<int>();

		void Reach( int node, int previous, Vector3 here, Vector3 there, float spent )
		{
			if ( Walk( here, there ) is not { } walk ) return;
			float next = spent + Seconds( here, walk ) + (node < 0 ? 0 : 0.8f);
			if ( cost.TryGetValue( node, out var best ) && best <= next ) return;
			cost[node] = next;
			via[node] = (previous, walk);
			open.Enqueue( node, next );
		}

		const int Start = -2, Goal = -1;
		open.Enqueue( Start, 0 );
		while ( open.TryDequeue( out int node, out float spent ) )
		{
			if ( node == Goal ) break;
			if ( !done.Add( node ) ) continue;
			var here = node == Start ? start : _links[node].To;
			Reach( Goal, node, here, goal, spent );
			for ( int i = 0; i < _links.Count; i++ )
			{
				if ( !done.Contains( i ) ) Reach( i, node, here, _links[i].From, spent );
			}
		}

		if ( !via.ContainsKey( Goal ) ) return null;

		var steps = new List<BotStep>();
		for ( int node = Goal; node != Start; node = via[node].Previous )
		{
			var leg = via[node].Walk.Select( p => new BotStep( AasTravel.Walk, p + up, 0 ) ).ToList();
			if ( node >= 0 )
			{
				var link = _links[node];
				leg.Add( new BotStep( link.Travel, link.To + up, 100 ) );
			}
			steps.InsertRange( 0, leg );
		}
		return (steps, cost[Goal]);
	}
}
