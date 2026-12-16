using System.Text.RegularExpressions;

namespace IdTech3;

/// <summary>Filling in a chat line: it can name lists of random phrases from botfiles/rnd.c.</summary>
public sealed partial class Bot
{
	static readonly Dictionary<string, Dictionary<string, List<string>>> PhraseLists = new();

	Dictionary<string, List<string>> Phrases()
	{
		if ( PhraseLists.TryGetValue( Game, out var known ) ) return known;
		if ( GameData.Find( Game ) is not { } game || game.Fs.ReadText( "botfiles/rnd.c" ) is not { } text ) return new();

		// NAME = { "phrase"; "with ", OTHER, " inside"; }  read a token at a time
		var lists = new Dictionary<string, List<string>>();
		List<string> list = null;
		var phrase = new System.Text.StringBuilder();
		string word = null;
		foreach ( Match token in Regex.Matches( text, @"//[^\n]*|""((?:\\.|[^""\\\n])*)""|(\w+)|([={};])" ) )
		{
			if ( token.Value.StartsWith( "//" ) ) continue;
			if ( list is null )
			{
				if ( token.Groups[2].Success ) word = token.Value;
				else if ( token.Value == "{" && word is not null ) lists[word] = list = new();
			}
			else if ( token.Value == "}" ) list = null;
			else if ( token.Value == ";" )
			{
				list.Add( phrase.ToString() );
				phrase.Clear();
			}
			else if ( token.Groups[1].Success ) phrase.Append( token.Groups[1].Value );
			else if ( token.Groups[2].Success ) phrase.Append( '{' ).Append( token.Value ).Append( '}' );
		}
		return PhraseLists[Game] = lists;
	}

	/// <summary>A list name becomes one of its phrases; anything else stands for whoever is spoken about.</summary>
	public string Fill( string line, string about )
	{
		var phrases = Phrases();
		for ( int depth = 0; depth < 4 && line.Contains( '{' ); depth++ )
		{
			line = Regex.Replace( line, @"\{([^{}]*)\}", m =>
				phrases.TryGetValue( m.Groups[1].Value, out var list ) && list.Count > 0 ? Sandbox.Game.Random.FromList( list ) : about );
		}
		return line.Replace( "~", "" ).Replace( "\\\"", "\"" );
	}
}
