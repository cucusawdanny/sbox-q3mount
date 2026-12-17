namespace IdTech3;

/// <summary>
/// The enabled components of one kind, kept as an array that is only rebuilt when one comes or goes.
/// Scanning the scene for them every half second for every bot was the main cost with many bots.
/// </summary>
public static class Registry<T> where T : Component
{
	static readonly List<T> Members = new();
	static T[] _snapshot = [];

	/// <summary>Safe to loop over while bots die or items are taken.</summary>
	public static IReadOnlyList<T> All => _snapshot;

	public static void Add( T item )
	{
		if ( Members.Contains( item ) ) return;
		Members.Add( item );
		_snapshot = Members.ToArray();
	}

	public static void Remove( T item )
	{
		if ( Members.Remove( item ) ) _snapshot = Members.ToArray();
	}
}
