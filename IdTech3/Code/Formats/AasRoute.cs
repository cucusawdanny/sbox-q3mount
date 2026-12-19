namespace IdTech3.Formats;

/// <summary>Shortest route over the area links of an <see cref="AasFile"/>.</summary>
public static class AasRoute
{
	/// <summary>Running speed is 320 units a second, so one unit costs about 0.31 hundredths.</summary>
	/// (At a world scale the units are bigger and the speed with them.)
	static float CostPerUnit => 100f / (320f * Q3Scale.S);

	/// <summary>Links any bot can follow without weapon tricks.</summary>
	public static bool Basic( AasTravel travel ) => travel is not (AasTravel.Invalid or AasTravel.RocketJump
		or AasTravel.BfgJump or AasTravel.Grapple or AasTravel.DoubleJump or AasTravel.RampJump or AasTravel.StrafeJump);

	/// <summary>
	/// The links to follow from <paramref name="from"/> to <paramref name="to"/> (player origins, map units).
	/// Empty when both are in one area, null when there is no route.
	/// </summary>
	public static List<AasReach> Find( AasFile aas, Vector3 from, Vector3 to, Func<AasTravel, bool> allowed = null, Func<Vector3, bool> avoid = null )
	{
		allowed ??= Basic;
		int start = aas.AreaAt( from ), goal = aas.AreaAt( to );
		if ( start == 0 || goal == 0 ) return null;
		// a bot already in lava or slime must still find its way out (the game routes from any area it is in)
		if ( (aas.Areas[start].Contents & 6) != 0 || (avoid is not null && avoid( from )) ) avoid = null;
		bool burning = avoid is null && (aas.Areas[start].Contents & 6) != 0;

		var cost = new Dictionary<int, float> { [start] = 0 };
		var at = new Dictionary<int, Vector3> { [start] = from };
		var via = new Dictionary<int, (int Area, int Reach)>();
		var open = new PriorityQueue<int, float>();
		open.Enqueue( start, 0 );

		while ( open.TryDequeue( out int area, out float queued ) )
		{
			if ( queued > cost[area] ) continue;
			if ( area == goal ) break;

			var a = aas.Areas[area];
			for ( int i = a.FirstReach; i < a.FirstReach + a.ReachCount; i++ )
			{
				if ( i < 0 || i >= aas.Reachability.Length ) continue;
				var r = aas.Reachability[i];
				if ( r.ToArea <= 0 || r.ToArea >= aas.Areas.Length || !allowed( r.Travel ) ) continue;
				// as TFL_DEFAULT: lava (AREACONTENTS_LAVA 2) and slime (4) areas are never travelled through
				if ( !burning && r.ToArea != goal && (aas.Areas[r.ToArea].Contents & 6) != 0 ) continue;
				// and any link landing in a volume the map marks as lava, slime or a deadly hurt
				if ( avoid is not null && avoid( r.End ) ) continue;

				float next = queued + (r.Start - at[area]).Length * CostPerUnit + r.Time;
				if ( cost.TryGetValue( r.ToArea, out float best ) && best <= next ) continue;

				cost[r.ToArea] = next;
				at[r.ToArea] = r.End;
				via[r.ToArea] = (area, i);
				open.Enqueue( r.ToArea, next );
			}
		}

		if ( !cost.ContainsKey( goal ) ) return null;

		var path = new List<AasReach>();
		for ( int area = goal; area != start; area = via[area].Area )
			path.Add( aas.Reachability[via[area].Reach] );
		path.Reverse();
		return path;
	}
}
