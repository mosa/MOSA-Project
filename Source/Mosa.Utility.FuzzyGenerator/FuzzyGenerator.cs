// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;
using System.Text;

namespace Mosa.Utility.FuzzyGenerator;

public sealed class FuzzyGenerator
{
	private const int Version = 4;
	private readonly int generation;
	private readonly int seed;
	private readonly int count;
	private readonly int perFile;
	private uint state;
	private int nextVariable;
	private int maxTernaryDepth;

	public FuzzyGenerator(int generation, int seed, int count, int perFile)
	{
		if (generation is not (1 or 2))
			throw new ArgumentOutOfRangeException(nameof(generation));
		if (count <= 0)
			throw new ArgumentOutOfRangeException(nameof(count));
		if (perFile <= 0)
			throw new ArgumentOutOfRangeException(nameof(perFile));

		this.generation = generation;
		this.seed = seed;
		this.count = count;
		this.perFile = perFile;
	}

	public void WriteTo(string directory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		var fileCount = (int)(((long)count + perFile - 1) / perFile);
		var paths = new string[fileCount];
		for (var index = 0; index < fileCount; index++)
		{
			paths[index] = Path.Combine(directory, $"FuzzGen{generation}_{index.ToString("D4", CultureInfo.InvariantCulture)}.cs");
			if (File.Exists(paths[index]))
				throw new IOException($"Output file already exists: {paths[index]}");
		}

		Directory.CreateDirectory(directory);
		state = unchecked((uint)seed) ^ 0x9E3779B9u;
		if (state == 0)
			state = 0x6D2B79F5u;

		for (var index = 0; index < fileCount; index++)
		{
			var start = (int)((long)index * perFile);
			var end = (int)Math.Min((long)start + perFile, count);
			var writer = new SourceWriter();
			writer.Line("// Copyright (c) MOSA Project. Licensed under the New BSD License.");
			writer.Line(FormattableString.Invariant($"// Fuzzy generator v{Version}, Gen{generation}, seed {seed}."));
			writer.Line();
			writer.Line($"namespace Mosa.UnitTests.Fuzzy.Gen{generation};");
			writer.Line();
			writer.Line($"public static class FuzzGen{generation}_{index.ToString("D4", CultureInfo.InvariantCulture)}");
			writer.Open();
			for (var method = start; method < end; method++)
			{
				if (method != start)
					writer.Line();
				WriteMethod(writer, method);
			}
			writer.Close();

			using var stream = new FileStream(paths[index], FileMode.CreateNew, FileAccess.Write, FileShare.None);
			using var output = new StreamWriter(stream, new UTF8Encoding(false));
			output.Write(writer.ToString());
		}
	}

	private void WriteMethod(SourceWriter writer, int method)
	{
		nextVariable = 0;
		var complexity = (int)((long)method * 20 / count);
		maxTernaryDepth = 1 + complexity / 7;
		writer.Line("[MosaUnitTest]");
		writer.Line($"public static int FuzzGen{generation}_Method{method.ToString("D4", CultureInfo.InvariantCulture)}()");
		writer.Open();
		writer.Line("unchecked");
		writer.Open();
		if (generation == 1)
			WriteGen1(writer, complexity);
		else
			WriteGen2(writer, complexity);
		writer.Close();
		writer.Close();
	}

	private void WriteGen1(SourceWriter writer, int complexity)
	{
		var variables = new List<string>();
		for (var i = 0; i < 5 + complexity; i++)
			Declare(writer, variables);
		writer.Line();
		for (var i = 0; i < 2 + complexity / 2; i++)
		{
			if (Next(2) == 0)
				WriteIf(writer, variables, 0, 1 + complexity / 7);
			else
				WriteSwitch(writer, variables);
			writer.Line();
		}
		writer.Line($"return {Expression(variables)};");
	}

	private void WriteIf(SourceWriter writer, List<string> variables, int depth, int maxDepth)
	{
		writer.Line($"if ({Condition(variables)})");
		writer.Open();
		WriteBranch(writer, variables, depth, maxDepth);
		writer.Close();
		writer.Line("else");
		writer.Open();
		WriteBranch(writer, variables, depth, maxDepth);
		writer.Close();
	}

	private void WriteBranch(SourceWriter writer, List<string> variables, int depth, int maxDepth)
	{
		var visible = new List<string>(variables);
		if (Next(2) == 0)
			Declare(writer, visible);
		writer.Line($"{Variable(visible)} = {Expression(visible)};");
		if (depth < maxDepth && Next(3) == 0)
			WriteIf(writer, visible, depth + 1, maxDepth);
	}

	private void WriteSwitch(SourceWriter writer, List<string> variables)
	{
		writer.Line($"switch ({Variable(variables)} % 5)");
		writer.Open();
		for (var i = 0; i < 5; i++)
		{
			writer.Line($"case {i}:");
			writer.Indent++;
			writer.Line($"{Variable(variables)} = {Expression(variables)};");
			writer.Line("break;");
			writer.Indent--;
		}
		writer.Line("default:");
		writer.Indent++;
		writer.Line($"{Variable(variables)} = {Expression(variables)};");
		writer.Line("break;");
		writer.Indent--;
		writer.Close();
	}

	private void WriteGen2(SourceWriter writer, int complexity)
	{
		var variables = new List<string>();
		for (var i = 0; i < 5 + complexity; i++)
			Declare(writer, variables);
		writer.Line();
		writer.Line($"var result = {Variable(variables)};");
		for (var i = 0; i < 10 + complexity * 2; i++)
		{
			var a = Variable(variables);
			var b = Variable(variables);
			var expression = Next(4) switch
			{
				0 => $"({a} * {b} + {a} - {b})",
				1 => $"(({a} ^ {b}) + ({a} & {b}))",
				2 => $"(({a} << ({b} & 31)) ^ ({b} >> 1))",
				_ => $"({a} * ({b} | 1) + {b} * 0)"
			};
			writer.Line($"result = (result + {expression}) ^ {Variable(variables)};");
		}
		writer.Line();
		writer.Line("return result;");
	}

	private void Declare(SourceWriter writer, List<string> variables)
	{
		var name = "v" + (++nextVariable).ToString(CultureInfo.InvariantCulture);
		variables.Add(name);
		writer.Line($"var {name} = {Next(100000000).ToString(CultureInfo.InvariantCulture)};");
	}

	private string Variable(List<string> variables) => variables[Next(variables.Count)];

	private string Condition(List<string> variables) => $"{Variable(variables)} {(Next(2) == 0 ? "<" : ">")} {Next(100000000).ToString(CultureInfo.InvariantCulture)}";

	private string Expression(List<string> variables)
	{
		if (Next(5) < 2)
			return SimpleExpression(variables);
		return ConditionalExpression(variables, 1 + Next(maxTernaryDepth));
	}

	private string ConditionalExpression(List<string> variables, int depth)
	{
		var otherwise = depth == 1 ? SimpleExpression(variables) : ConditionalExpression(variables, depth - 1);
		return $"({Condition(variables)}) ? {SimpleExpression(variables)} : ({otherwise})";
	}

	private string SimpleExpression(List<string> variables)
	{
		return Binary(Binary(Variable(variables), variables), variables);
	}

	private string Binary(string left, List<string> variables)
	{
		var op = Next(10);
		var right = op is 3 or 4 ? (Next(999) + 1).ToString(CultureInfo.InvariantCulture) : Variable(variables);
		var symbol = op switch { 0 => "+", 1 => "-", 2 => "*", 3 => "/", 4 => "%", 5 => "&", 6 => "|", 7 => "^", 8 => "<<", _ => ">>" };
		return $"({left} {symbol} {right})";
	}

	private int Next(int maximum)
	{
		state ^= state << 13;
		state ^= state >> 17;
		state ^= state << 5;
		return (int)(state % (uint)maximum);
	}

	private sealed class SourceWriter
	{
		private readonly StringBuilder builder = new();
		public int Indent { get; set; }

		public void Line(string text = "")
		{
			if (text.Length != 0)
				builder.Append('\t', Indent).Append(text);
			builder.Append('\n');
		}

		public void Open()
		{
			Line("{");
			Indent++;
		}

		public void Close()
		{
			Indent--;
			Line("}");
		}

		public override string ToString() => builder.ToString();
	}
}
