namespace IdTech3.Formats;

/// <summary>How a bot gets from one navigation area to another.</summary>
public enum AasTravel
{
	Invalid = 1, Walk, Crouch, BarrierJump, Jump, Ladder, WalkOffLedge, Swim, WaterJump, Teleport,
	Elevator, RocketJump, BfgJump, Grapple, DoubleJump, RampJump, StrafeJump, JumpPad, FuncBob
}

public struct AasArea
{
	public Vector3 Mins, Maxs, Center;
	public int Contents, Flags, PresenceType, Cluster, FirstReach, ReachCount;
}

public struct AasReach
{
	public int ToArea, Face, Edge;
	public Vector3 Start, End;
	public AasTravel Travel;
	/// <summary>Hundredths of a second.</summary>
	public int Time;
}

/// <summary>
/// Reader for the navigation file shipped next to a map (maps/NAME.aas, "EAAS" version 5 or 4).
/// Only what route finding needs is kept: areas, the links between them and the lookup tree.
/// </summary>
public sealed class AasFile
{
	const int LumpCount = 14;
	const int HeaderSize = 12 + LumpCount * 8;
	const int PlaneLump = 2, AreaLump = 7, SettingsLump = 8, ReachLump = 9, NodeLump = 10;
	const int PlaneSize = 20, AreaSize = 48, SettingsSize = 28, ReachSize = 44, NodeSize = 12;

	/// <summary>Area 0 is a dummy.</summary>
	public AasArea[] Areas { get; private set; }
	public AasReach[] Reachability { get; private set; }
	public int BspChecksum { get; private set; }

	(Vector3 Normal, float Dist)[] _planes;
	(int Plane, int Front, int Back)[] _nodes;

	public static AasFile Load( byte[] data, float scale = 1 )
	{
		if ( data is null || data.Length < HeaderSize || data[0] != 'E' || data[1] != 'A' || data[2] != 'A' || data[3] != 'S' )
			return null;

		int version = new Bin( data ).I32( 4 );
		if ( version is not (4 or 5) ) return null;

		// version 5 scrambles the header after the version number
		var header = data.AsSpan( 0, HeaderSize ).ToArray();
		if ( version == 5 )
		{
			for ( int i = 8; i < HeaderSize; i++ )
				header[i] ^= (byte)((i - 8) * 119);
		}

		var h = new Bin( header );
		var b = new Bin( data );

		bool valid = true;
		(int Offset, int Count) Lump( int index, int size )
		{
			int offset = h.I32( 12 + index * 8 ), length = h.I32( 16 + index * 8 );
			if ( !b.Has( offset, length ) || length % size != 0 ) { valid = false; return default; }
			return (offset, length / size);
		}

		var planes = Lump( PlaneLump, PlaneSize );
		var areas = Lump( AreaLump, AreaSize );
		var settings = Lump( SettingsLump, SettingsSize );
		var reach = Lump( ReachLump, ReachSize );
		var nodes = Lump( NodeLump, NodeSize );
		if ( !valid || settings.Count != areas.Count ) return null;

		var file = new AasFile
		{
			BspChecksum = h.I32( 8 ),
			Areas = new AasArea[areas.Count],
			Reachability = new AasReach[reach.Count],
			_planes = new (Vector3, float)[planes.Count],
			_nodes = new (int, int, int)[nodes.Count],
		};

		for ( int i = 0; i < planes.Count; i++ )
		{
			int o = planes.Offset + i * PlaneSize;
			file._planes[i] = (b.V3( o ), b.F32( o + 12 ) * scale);
		}

		for ( int i = 0; i < nodes.Count; i++ )
		{
			int o = nodes.Offset + i * NodeSize;
			file._nodes[i] = (b.I32( o ), b.I32( o + 4 ), b.I32( o + 8 ));
		}

		for ( int i = 0; i < areas.Count; i++ )
		{
			int o = areas.Offset + i * AreaSize, s = settings.Offset + i * SettingsSize;
			file.Areas[i] = new AasArea
			{
				Mins = b.V3( o + 12 ) * scale,
				Maxs = b.V3( o + 24 ) * scale,
				Center = b.V3( o + 36 ) * scale,
				Contents = b.I32( s ),
				Flags = b.I32( s + 4 ),
				PresenceType = b.I32( s + 8 ),
				Cluster = b.I32( s + 12 ),
				ReachCount = b.I32( s + 20 ),
				FirstReach = b.I32( s + 24 ),
			};
		}

		for ( int i = 0; i < reach.Count; i++ )
		{
			int o = reach.Offset + i * ReachSize;
			file.Reachability[i] = new AasReach
			{
				ToArea = b.I32( o ),
				Face = b.I32( o + 4 ),
				Edge = b.I32( o + 8 ),
				Start = b.V3( o + 12 ) * scale,
				End = b.V3( o + 24 ) * scale,
				Travel = (AasTravel)(b.I32( o + 36 ) & 0xFFFFFF),
				Time = b.U16( o + 40 ),
			};
		}

		return file;
	}

	/// <summary>The area containing a player origin, in map units. 0 when inside solid.</summary>
	public int AreaAt( Vector3 point )
	{
		int node = 1;
		// bounded so a broken tree cannot loop forever
		for ( int step = 0; step <= _nodes.Length && node > 0 && node < _nodes.Length; step++ )
		{
			var n = _nodes[node];
			if ( n.Plane < 0 || n.Plane >= _planes.Length ) return 0;
			var plane = _planes[n.Plane];
			node = Vector3.Dot( point, plane.Normal ) - plane.Dist > 0 ? n.Front : n.Back;
		}
		return node < 0 && -node < Areas.Length ? -node : 0;
	}
}
