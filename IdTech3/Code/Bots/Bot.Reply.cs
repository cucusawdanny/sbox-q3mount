using System.Text;
using System.Text.RegularExpressions;

namespace IdTech3;

/// <summary>Answering what the player says, from botfiles/rchat.c: keywords, a priority, and lines to answer with.</summary>
public sealed partial class Bot
{
	sealed record ReplyRule( string[] Keys, int Priority, List<string> Lines );

	static readonly Dictionary<string, List<ReplyRule>> ReplyRules = new();

	static List<ReplyRule> Rules( string game )
	{
		if ( ReplyRules.TryGetValue( game, out var known ) ) return known;
		var rules = new List<ReplyRule>();
		ReplyRules[game] = rules;
		if ( GameData.Find( game ) is not { } data || data.Fs.ReadText( "botfiles/rchat.c" ) is not { } text ) return rules;

		var tokens = Regex.Matches( text, @"//[^\n]*|/\*.*?\*/|""((?:\\.|[^""\\\n])*)""|(\w+)|([\[\]{}=;,])", RegexOptions.Singleline )
			.Where( t => !t.Value.StartsWith( "//" ) && !t.Value.StartsWith( "/*" ) ).ToList();
		for ( int i = 0; i < tokens.Count; i++ )
		{
			if ( tokens[i].Value != "[" ) continue;
			var keys = new List<string>();
			int j = i + 1;
			for ( ; j < tokens.Count && tokens[j].Value != "]"; j++ )
				if ( tokens[j].Groups[1].Success ) keys.Add( tokens[j].Groups[1].Value.ToLowerInvariant() );
			// = priority {
			if ( j + 3 >= tokens.Count || tokens[j + 1].Value != "=" || !int.TryParse( tokens[j + 2].Value, out var priority ) || tokens[j + 3].Value != "{" ) continue;

			var lines = new List<string>();
			var line = new StringBuilder();
			for ( j += 4; j < tokens.Count && tokens[j].Value != "}"; j++ )
			{
				var t = tokens[j];
				if ( t.Value == ";" ) { if ( line.Length > 0 ) lines.Add( line.ToString() ); line.Clear(); }
				else if ( t.Groups[1].Success ) line.Append( t.Groups[1].Value );
				else if ( t.Groups[2].Success ) line.Append( '{' ).Append( t.Value ).Append( '}' );
			}
			if ( keys.Count > 0 && lines.Count > 0 ) rules.Add( new( keys.ToArray(), priority, lines ) );
			i = j;
		}
		return rules;
	}

	/// <summary>The line this bot would answer a message with, or null when nothing in it is understood.</summary>
	public string ReplyTo( string message, string from )
	{
		var said = " " + Regex.Replace( message.ToLowerInvariant(), @"[^\w']+", " " ).Trim() + " ";
		ReplyRule best = null;
		foreach ( var rule in Rules( Game ) )
		{
			if ( best is not null && rule.Priority <= best.Priority ) continue;
			if ( rule.Keys.Any( k => said.Contains( " " + k + " " ) ) ) best = rule;
		}
		return best is null ? null : Fill( Sandbox.Game.Random.FromList( best.Lines ), from );
	}

	/// <summary>The player spoke: the bot that was named, or else one of them, answers a moment later.</summary>
	public static string Heard( string message, string from )
	{
		var bots = Registry<Bot>.All.Where( b => b.IsValid && b.Alive ).ToList();
		if ( bots.Count == 0 || !Q3Settings.Chat ) return null;
		var lower = message.ToLowerInvariant();
		var speaker = bots.FirstOrDefault( b => lower.Contains( b.DisplayName.ToLowerInvariant() ) ) ?? Sandbox.Game.Random.FromList( bots );
		var line = speaker.ReplyTo( message, from );
		if ( line is null ) return null;
		_ = speaker.Answer( line );
		return $"{speaker.DisplayName}: {line}";
	}

	async Task Answer( string line )
	{
		await GameTask.DelaySeconds( Sandbox.Game.Random.Float( 1, 2.5f ) );
		if ( IsValid && Alive ) Match.Say( $"{DisplayName}: {line}" );
	}
}
