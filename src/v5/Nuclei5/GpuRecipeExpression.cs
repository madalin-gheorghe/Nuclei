using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Nuclei5
{
    internal sealed class GpuRecipeExpression
    {
        const int MaxTokens = 128;
        internal const int MaximumInputs = 16;
        internal const int MaximumHistory = 32;
        internal static readonly Regex Symbol = new Regex(@"\A[A-Za-z_][A-Za-z_0-9]*\z", RegexOptions.CultureInvariant);
        static readonly Regex Token = new Regex(@"\G\s*(?:(?<number>(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?)|(?<symbol>[A-Za-z_][A-Za-z_0-9]*)|(?<operator><=|>=|==|!=|[-+*/(),?:<>×]))", RegexOptions.CultureInvariant);
        static readonly string[][] Operators = { new[] { "==", "!=" }, new[] { "<", "<=", ">", ">=" }, new[] { "+", "-" }, new[] { "*", "/" } };
        readonly Dictionary<string, int> symbols;
        readonly List<string> tokens = new List<string>();
        readonly List<(int Input, int Delay)> bindings = new List<(int, int)>();
        int cursor;

        GpuRecipeExpression(string expression, IReadOnlyList<string> names)
        {
            if (expression.Length > 512) throw new FormatException("Expression exceeds 512 characters.");
            symbols = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < names.Count; i++)
            {
                if (!Symbol.IsMatch(names[i]) || symbols.ContainsKey(names[i]))
                    throw new FormatException("Use unique input names with letters, digits or underscores, starting with a letter or underscore.");
                symbols.Add(names[i], i);
            }
            expression = expression.Trim();
            for (int index = 0; index < expression.Length;)
            {
                Match token = Token.Match(expression, index);
                if (!token.Success) throw new FormatException("Unexpected character at position " + (index + 1) + ".");
                tokens.Add(token.Value.Trim().Replace('×', '*'));
                if (tokens.Count > MaxTokens) throw new FormatException("Expression exceeds " + MaxTokens + " tokens.");
                index += token.Length;
            }
        }

        internal static (string Code, IReadOnlyList<(int Input, int Delay)> Bindings) Parse(string expression, IReadOnlyList<string> names)
        {
            var parser = new GpuRecipeExpression(expression, names);
            string code = parser.Conditional();
            if (parser.Peek != null) throw new FormatException("Unexpected token " + parser.Peek + ".");
            return (code, parser.bindings);
        }

        string Peek => cursor < tokens.Count ? tokens[cursor] : null;

        bool Accept(string token)
        {
            if (Peek != token) return false;
            cursor++;
            return true;
        }

        void Require(string token)
        {
            if (!Accept(token)) throw new FormatException("Expected '" + token + "'.");
        }

        string Conditional()
        {
            string condition = Binary(0);
            if (!Accept("?")) return condition;
            string yes = Conditional();
            Require(":");
            string no = Conditional();
            return "((" + condition + ") != 0.0f ? " + yes + " : " + no + ")";
        }

        string Binary(int level)
        {
            if (level == Operators.Length) return Unary();
            string left = Binary(level + 1);
            while (Array.IndexOf(Operators[level], Peek) >= 0)
            {
                string op = tokens[cursor++];
                string right = Binary(level + 1);
                if (op == "/" && TryLiteral(right, out float denominator) && denominator == 0)
                    throw new FormatException("Division by a literal zero is invalid.");
                string operation = op == "/" ? $"RecipeDivide({left}, {right})" : $"({left} {op} {right})";
                left = level < 2 ? "(" + operation + " ? 1.0f : 0.0f)" : operation;
            }
            return left;
        }

        string Unary()
        {
            if (Accept("-")) return "(-" + Unary() + ")";
            if (Accept("+")) return Unary();
            if (Accept("("))
            {
                string expression = Conditional();
                Require(")");
                return expression;
            }
            string token = Peek;
            if (token == null) throw new FormatException("Expected a variable, number or function.");
            cursor++;
            if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            {
                if (!float.IsNaN(value) && !float.IsInfinity(value)) return value.ToString("0.0########E+0", CultureInfo.InvariantCulture) + "f";
                throw new FormatException("Numeric literals must be finite GPU scalars.");
            }
            if (Accept("(")) return Function(token.ToLowerInvariant());
            return Bind(token, 0);
        }

        string Function(string name)
        {
            if (name == "history")
            {
                string variable = Peek;
                if (variable == null) throw new FormatException("history requires a field name and a delay.");
                cursor++;
                Require(",");
                if (!int.TryParse(Peek, NumberStyles.None, CultureInfo.InvariantCulture, out int delay) || delay < 1 || delay > MaximumHistory)
                    throw new FormatException("history delay must be an integer from 1 to " + MaximumHistory + ".");
                cursor++;
                Require(")");
                return Bind(variable, delay);
            }

            int count;
            switch (name)
            {
                case "abs": count = 1; break;
                case "min":
                case "max": count = 2; break;
                case "clamp": count = 3; break;
                case "remap": count = 5; break;
                default: throw new FormatException("Unknown function '" + name + "'.");
            }
            var arguments = new string[count];
            for (int i = 0; i < count; i++)
            {
                if (i != 0) Require(",");
                arguments[i] = Conditional();
            }
            Require(")");
            if (name == "remap")
            {
                if (TryLiteral(arguments[1], out float start) && TryLiteral(arguments[2], out float end) && start == end)
                    throw new FormatException("Remap input bounds must define a nonzero interval.");
                name = "RecipeRemap";
            }
            return name + "(" + string.Join(", ", arguments) + ")";
        }

        // Inspect only the normalized output of this parser. An inner clamp is
        // not an output bound, for example clamp(A, 0, 1) * Gain.
        internal static bool TryOutputBounds(string code, out float min, out float max)
        {
            min = max = 0;
            if (string.IsNullOrEmpty(code)) return false;
            if (TryLiteral(code, out min)) { max = min; return true; }
            if (!code.StartsWith("clamp(", StringComparison.Ordinal) || !code.EndsWith(")", StringComparison.Ordinal))
                return false;
            int first = -1, second = -1, depth = 0;
            for (int i = 6; i < code.Length - 1; i++)
            {
                if (code[i] == '(') depth++;
                else if (code[i] == ')' && --depth < 0) return false;
                else if (code[i] == ',' && depth == 0)
                {
                    if (first < 0) first = i;
                    else if (second < 0) second = i;
                    else return false;
                }
            }
            return first > 0 && second > first && depth == 0
                && TryLiteral(code.Substring(first + 1, second - first - 1).Trim(), out min)
                && TryLiteral(code.Substring(second + 1, code.Length - second - 2).Trim(), out max)
                && min <= max;
        }

        static bool TryLiteral(string code, out float value)
        {
            if (code.StartsWith("(-", StringComparison.Ordinal) && code.EndsWith(")", StringComparison.Ordinal)
                && TryLiteral(code.Substring(2, code.Length - 3), out value))
            {
                value = -value;
                return true;
            }
            return code.EndsWith("f", StringComparison.Ordinal)
                ? float.TryParse(code.Substring(0, code.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                : float.TryParse(code, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        string Bind(string variable, int delay)
        {
            if (!symbols.TryGetValue(variable, out int input)) throw new FormatException("Unknown input '" + variable + "'.");
            int index = bindings.IndexOf((input, delay));
            if (index < 0)
            {
                index = bindings.Count;
                if (index == MaximumInputs) throw new FormatException("Expression can use at most " + MaximumInputs + " input and history combinations.");
                bindings.Add((input, delay));
            }
            return "Input" + index.ToString(CultureInfo.InvariantCulture) + "(index)";
        }
    }
}
