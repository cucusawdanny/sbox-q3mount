using System.Globalization;
using System.Text;

namespace IdTech3.Formats;

/// <summary>A node of a preference weight: either a value, or a choice on one inventory slot.</summary>
public sealed class BotWeight
{
	public int Inventory = -1;
	/// <summary>"case N" applies while the slot holds less than N.</summary>
	public List<(int Below, BotWeight Node)> Cases;
	public BotWeight Default;
	public float Value;

	public float Evaluate( Func<int, int> inventory )
	{
		if ( Cases is null ) return Value;
		int have = inventory( Inventory );
		foreach ( var (below, node) in Cases )
			if ( have < below ) return node.Evaluate( inventory );
		return Default?.Evaluate( inventory ) ?? 0;
	}
}

/// <summary>One "iteminfo", "weaponinfo" or "projectileinfo" block.</summary>
public sealed class BotInfo
{
	public string Kind, Name;
	public readonly Dictionary<string, string> Fields = new( StringComparer.OrdinalIgnoreCase );
}

/// <summary>Everything one bot script (and the files it includes) defines.</summary>
public sealed class BotScript
{
	/// <summary>Skill level (1-5), then characteristic number. Text is unquoted.</summary>
	public readonly Dictionary<int, Dictionary<int, string>> Skills = new();
	/// <summary>#defines that are a single number, e.g. the slot numbers in inv.h.</summary>
	public readonly Dictionary<string, float> Constants = new( StringComparer.Ordinal );
	public readonly Dictionary<string, BotWeight> Weights = new( StringComparer.OrdinalIgnoreCase );
	public readonly List<BotInfo> Infos = new();
	/// <summary>Chat name, then message type, then lines. "{x}" marks a value the game fills in.</summary>
	public readonly Dictionary<string, Dictionary<string, List<string>>> Chats = new( StringComparer.OrdinalIgnoreCase );
}

/// <summary>
/// Reads the text files under botfiles/: a small C preprocessor (#include, #define, #ifdef)
/// followed by the block formats the bot files use.
/// </summary>
public sealed class BotFileReader
{
	record struct Token( string Text, bool Quoted, int Line );
	record struct Macro( string[] Args, List<Token> Body );

	const int MaxDepth = 16;

	readonly Func<string, string> _read;
	readonly Dictionary<string, Macro> _macros = new( StringComparer.Ordinal );
	readonly List<Token> _tokens = new();
	int _pos;

	BotFileReader( Func<string, string> read ) => _read = read;

	/// <param name="read">Returns a file's text by path, or null.</param>
	/// <param name="path">For example "botfiles/bots/sarge_c.c".</param>
	public static BotScript Load( Func<string, string> read, string path )
	{
		var reader = new BotFileReader( read );
		if ( !reader.Preprocess( path, 0 ) ) return null;
		return reader.Parse();
	}

	// ------------------------------------------------------------------ preprocessor

	bool Preprocess( string path, int depth )
	{
		var text = _read( path );
		if ( text is null || depth > MaxDepth ) return false;

		var lines = Lex( text ).GroupBy( t => t.Line ).Select( g => g.ToList() );
		var active = new Stack<bool>();

		foreach ( var line in lines )
		{
			bool enabled = !active.Contains( false );
			if ( line[0].Text != "#" || line[0].Quoted )
			{
				if ( enabled ) _tokens.AddRange( line );
				continue;
			}

			var directive = line.Count > 1 ? line[1].Text : "";
			var name = line.Count > 2 ? line[2].Text : "";
			switch ( directive )
			{
				case "ifdef": active.Push( _macros.ContainsKey( name ) ); break;
				case "ifndef": active.Push( !_macros.ContainsKey( name ) ); break;
				case "else": if ( active.Count > 0 ) active.Push( !active.Pop() ); break;
				case "endif": if ( active.Count > 0 ) active.Pop(); break;
				case "define" when enabled && name.Length > 0: Define( line ); break;
				case "include" when enabled: Include( path, name, depth ); break;
			}
		}
		return true;
	}

	void Include( string from, string name, int depth )
	{
		// relative to the including file first, then to botfiles/
		var local = PathUtil.Normalize( $"{PathUtil.Directory( from )}/{name}" );
		if ( !Preprocess( local, depth + 1 ) )
			Preprocess( PathUtil.Normalize( $"botfiles/{name}" ), depth + 1 );
	}

	void Define( List<Token> line )
	{
		var name = line[2].Text;
		int body = 3;
		string[] args = null;

		// a function-like macro has "(" touching its name, which the lexer marks with a "(" suffix token
		if ( line.Count > 3 && line[3].Text == "((" )
		{
			var list = new List<string>();
			for ( body = 4; body < line.Count && line[body].Text != ")"; body++ )
				if ( line[body].Text != "," ) list.Add( line[body].Text );
			body++;
			args = list.ToArray();
		}

		_macros[name] = new Macro( args, line.Skip( body ).ToList() );
	}

	static List<Token> Lex( string text )
	{
		var tokens = new List<Token>();
		int i = 0, line = 0;
		bool Word( char c ) => char.IsLetterOrDigit( c ) || c is '_' or '.';

		while ( i < text.Length )
		{
			char c = text[i];
			char next = i + 1 < text.Length ? text[i + 1] : '\0';

			if ( c == '\n' ) { line++; i++; }
			else if ( c == '\\' && (next == '\n' || next == '\r') )
			{
				// line continuation: swallow the newline without advancing the line number
				i += next == '\r' && i + 2 < text.Length && text[i + 2] == '\n' ? 3 : 2;
			}
			else if ( c <= ' ' ) i++;
			else if ( c == '/' && next == '/' )
			{
				while ( i < text.Length && text[i] != '\n' ) i++;
			}
			else if ( c == '/' && next == '*' )
			{
				for ( i += 2; i < text.Length && !(text[i] == '*' && i + 1 < text.Length && text[i + 1] == '/'); i++ )
					if ( text[i] == '\n' ) line++;
				i += 2;
			}
			else if ( c == '"' )
			{
				var s = new StringBuilder();
				for ( i++; i < text.Length && text[i] != '"' && text[i] != '\n'; i++ )
				{
					if ( text[i] == '\\' && i + 1 < text.Length ) i++;
					s.Append( text[i] );
				}
				i++;
				tokens.Add( new Token( s.ToString(), true, line ) );
			}
			else if ( Word( c ) )
			{
				int start = i;
				while ( i < text.Length && Word( text[i] ) ) i++;
				tokens.Add( new Token( text[start..i], false, line ) );
				// "#define NAME(" : remember that no space separated them
				if ( i < text.Length && text[i] == '(' && tokens.Count >= 3 && tokens[^2].Text == "define" && tokens[^3].Text == "#" )
				{
					tokens.Add( new Token( "((", false, line ) );
					i++;
				}
			}
			else
			{
				tokens.Add( new Token( c.ToString(), false, line ) );
				i++;
			}
		}
		return tokens;
	}

	/// <summary>Replace macro uses in the collected tokens.</summary>
	void Expand( List<Token> input, List<Token> output, int depth )
	{
		for ( int i = 0; i < input.Count; i++ )
		{
			var t = input[i];
			if ( t.Quoted || depth > MaxDepth || !_macros.TryGetValue( t.Text, out var macro ) )
			{
				output.Add( t );
				continue;
			}

			if ( macro.Args is null )
			{
				Expand( macro.Body, output, depth + 1 );
				continue;
			}

			if ( i + 1 >= input.Count || input[i + 1].Text is not ("(" or "((") )
			{
				output.Add( t );
				continue;
			}

			var values = new List<List<Token>> { new() };
			int open = 1;
			for ( i += 2; i < input.Count; i++ )
			{
				var u = input[i];
				if ( !u.Quoted && u.Text == "(" ) open++;
				if ( !u.Quoted && u.Text == ")" && --open == 0 ) break;
				if ( !u.Quoted && u.Text == "," && open == 1 ) values.Add( new() );
				else values[^1].Add( u );
			}

			var body = new List<Token>();
			foreach ( var b in macro.Body )
			{
				int arg = b.Quoted ? -1 : Array.IndexOf( macro.Args, b.Text );
				if ( arg >= 0 && arg < values.Count ) body.AddRange( values[arg] );
				else body.Add( b );
			}
			Expand( body, output, depth + 1 );
		}
	}

	// ------------------------------------------------------------------ blocks

	bool AtEnd => _pos >= _tokens.Count;
	string Peek => AtEnd ? "" : _tokens[_pos].Text;
	Token Next() => AtEnd ? new Token( "", false, 0 ) : _tokens[_pos++];
	bool Is( string text ) => !AtEnd && !_tokens[_pos].Quoted && _tokens[_pos].Text == text;

	bool Take( string text )
	{
		if ( !Is( text ) ) return false;
		_pos++;
		return true;
	}

	BotScript Parse()
	{
		var expanded = new List<Token>();
		Expand( _tokens, expanded, 0 );
		_tokens.Clear();
		_tokens.AddRange( expanded );

		var script = new BotScript();
		foreach ( var (name, macro) in _macros )
		{
			if ( macro.Args is null && macro.Body.Count == 1 && float.TryParse( macro.Body[0].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v ) )
				script.Constants[name] = v;
		}
		while ( !AtEnd )
		{
			var keyword = Next().Text;
			switch ( keyword )
			{
				case "skill": ParseSkill( script ); break;
				case "weight":
				{
					var name = Next().Text;
					script.Weights[name] = ParseStatement();
					break;
				}
				case "iteminfo":
				case "weaponinfo":
				case "projectileinfo":
					ParseInfo( script, keyword );
					break;
				case "chat": ParseChat( script ); break;
			}
		}
		return script;
	}

	void ParseSkill( BotScript script )
	{
		int level = (int)Expression();
		if ( !Take( "{" ) ) return;
		var values = script.Skills[level] = new();
		while ( !AtEnd && !Take( "}" ) )
		{
			int key = (int)Expression();
			values[key] = !AtEnd && _tokens[_pos].Quoted ? Next().Text : Number( Expression() );
		}
	}

	BotWeight ParseStatement()
	{
		if ( Take( "{" ) )
		{
			var inner = ParseStatement();
			Take( "}" );
			return inner;
		}

		var node = new BotWeight();
		var word = Next().Text;
		if ( word == "return" )
		{
			if ( Peek == "balance" )
			{
				_pos++;
				Take( "(" );
				// balance(value, min, max): min and max only matter to weight evolution, which we don't do
				node.Value = Expression();
				while ( Take( "," ) ) Expression();
				Take( ")" );
			}
			else node.Value = Expression();
			Take( ";" );
			return node;
		}

		if ( word != "switch" ) return node;

		Take( "(" );
		node.Inventory = (int)Expression();
		Take( ")" );
		Take( "{" );
		node.Cases = new();
		while ( !AtEnd && !Take( "}" ) )
		{
			var label = Next().Text;
			if ( label == "case" )
			{
				int below = (int)Expression();
				Take( ":" );
				node.Cases.Add( (below, ParseStatement()) );
			}
			else if ( label == "default" )
			{
				Take( ":" );
				node.Default = ParseStatement();
			}
		}
		return node;
	}

	void ParseInfo( BotScript script, string kind )
	{
		var info = new BotInfo { Kind = kind };
		if ( !Is( "{" ) ) info.Name = Next().Text;
		if ( !Take( "{" ) ) return;

		while ( !AtEnd && !Take( "}" ) )
		{
			var key = Next().Text;
			info.Fields[key] = Value();
		}

		// weaponinfo and projectileinfo carry their name as a field
		if ( info.Name is null && info.Fields.TryGetValue( "name", out var name ) ) info.Name = name;
		script.Infos.Add( info );
	}

	string Value()
	{
		if ( AtEnd ) return "";
		if ( _tokens[_pos].Quoted ) return Next().Text;

		if ( Take( "{" ) )
		{
			var parts = new List<string>();
			while ( !AtEnd && !Take( "}" ) )
			{
				if ( !Take( "," ) ) parts.Add( Number( Expression() ) );
			}
			return string.Join( " ", parts );
		}

		return Number( Expression() );
	}

	void ParseChat( BotScript script )
	{
		var name = Next().Text;
		if ( !Take( "{" ) ) return;
		var types = script.Chats[name] = new( StringComparer.OrdinalIgnoreCase );

		while ( !AtEnd && !Take( "}" ) )
		{
			if ( Next().Text != "type" ) continue;
			var type = Next().Text;
			if ( !Take( "{" ) ) continue;
			var lines = types[type] = new();
			var line = new StringBuilder();
			while ( !AtEnd && !Take( "}" ) )
			{
				if ( Take( ";" ) )
				{
					lines.Add( line.ToString() );
					line.Clear();
				}
				else if ( !Take( "," ) )
				{
					var t = Next();
					if ( t.Quoted ) line.Append( t.Text );
					else line.Append( '{' ).Append( t.Text ).Append( '}' );
				}
			}
		}
	}

	// ------------------------------------------------------------------ expressions

	static string Number( float value ) => value.ToString( CultureInfo.InvariantCulture );

	/// <summary>Arithmetic, | for flags, comparisons and ?: (the item weights clamp with them).</summary>
	float Expression()
	{
		float value = Compare();
		if ( !Take( "?" ) ) return value;
		float yes = Expression();
		Take( ":" );
		float no = Expression();
		return value != 0 ? yes : no;
	}

	float Compare()
	{
		float value = Flags();
		if ( Take( "<" ) ) return value < Flags() ? 1 : 0;
		if ( Take( ">" ) ) return value > Flags() ? 1 : 0;
		return value;
	}

	float Flags()
	{
		float value = Sum();
		while ( Take( "|" ) ) value = (int)value | (int)Sum();
		return value;
	}

	float Sum()
	{
		float value = Product();
		while ( true )
		{
			if ( Take( "+" ) ) value += Product();
			else if ( Take( "-" ) ) value -= Product();
			else return value;
		}
	}

	float Product()
	{
		float value = Operand();
		while ( true )
		{
			if ( Take( "*" ) ) value *= Operand();
			else if ( Take( "/" ) )
			{
				float d = Operand();
				value = d == 0 ? 0 : value / d;
			}
			else return value;
		}
	}

	float Operand()
	{
		if ( Take( "-" ) ) return -Operand();
		if ( Take( "$" ) )
		{
			// $evalint(x) / $evalfloat(x)
			bool whole = Next().Text == "evalint";
			float result = Operand();
			return whole ? (int)result : result;
		}
		if ( Take( "(" ) || Take( "((" ) )
		{
			float inner = Expression();
			Take( ")" );
			return inner;
		}
		return float.TryParse( Next().Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v ) ? v : 0;
	}
}
