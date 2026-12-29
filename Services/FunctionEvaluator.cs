using System.Globalization;

namespace Lumaris.Services;

/// Evaluateur mathématique borné pour le grapheur Windows. Les expressions
/// sont interprétées localement ; aucun code fourni par l’utilisateur n’est exécuté.
public static class FunctionEvaluator
{
    public static bool TryEvaluate(string expression, double x, out double result, out string error)
        => TryEvaluate(expression, x, double.NaN, out result, out error);

    /// Évalue également les variables n et u utilisées par les suites
    /// explicites et récurrentes du grapheur partagé avec le site.
    public static bool TryEvaluate(string expression, double n, double u, out double result, out string error)
    {
        result = double.NaN; error = "";
        if (string.IsNullOrWhiteSpace(expression) || expression.Length > 240)
        { error = "Saisis une expression de 1 à 240 caractères."; return false; }
        try
        {
            var parser = new Parser(expression.Replace("−", "-").Replace("π", "pi").Replace("×", "*").Replace("·", "*").Replace("÷", "/"), n, u);
            result = parser.Parse();
            if (!double.IsFinite(result)) { error = "L’expression n’est pas définie à cet endroit."; return false; }
            return true;
        }
        catch (FormatException ex) { error = ex.Message; return false; }
        catch { error = "Expression incorrecte."; return false; }
    }

    private sealed class Parser
    {
        private readonly string _text;
        private readonly double _n;
        private readonly double _u;
        private int _index;

        public Parser(string text, double n, double u) { _text = text; _n = n; _u = u; }

        public double Parse()
        {
            var value = Sum(); Skip();
            if (_index != _text.Length) throw new FormatException($"Expression incorrecte près de « {_text[_index]} ». ");
            return value;
        }

        private double Sum()
        {
            var value = Product();
            while (true)
            {
                Skip();
                if (Take('+')) value += Product();
                else if (Take('-')) value -= Product();
                else return value;
            }
        }

        private double Product()
        {
            var value = Unary();
            while (true)
            {
                Skip();
                if (Take('*')) value *= Unary();
                else if (Take('/')) value /= Unary();
                else if (Take('%')) value %= Unary();
                else if (StartsPrimary()) value *= Unary(); // notation usuelle : 2x, 2(x+1)
                else return value;
            }
        }

        private double Unary()
        {
            Skip();
            if (Take('+')) return Unary();
            if (Take('-')) return -Unary();
            return Power();
        }

        private double Power()
        {
            var value = Primary();
            Skip();
            if (Take('^')) value = Math.Pow(value, Unary());
            return value;
        }

        private double Primary()
        {
            Skip();
            if (Take('('))
            {
                var inner = Sum(); Skip();
                if (!Take(')')) throw new FormatException("Parenthèse fermante manquante.");
                return inner;
            }
            if (_index < _text.Length && (char.IsDigit(_text[_index]) || _text[_index] == '.' || _text[_index] == ','))
                return Number();
            if (_index < _text.Length && char.IsLetter(_text[_index]))
            {
                var start = _index;
                while (_index < _text.Length && char.IsLetter(_text[_index])) _index++;
                var name = _text[start.._index].ToLowerInvariant();
                if (name is "x" or "n") return _n;
                if (name == "u")
                {
                    if (!double.IsFinite(_u)) throw new FormatException("La variable u est disponible uniquement dans une suite récurrente.");
                    return _u;
                }
                if (name == "pi") return Math.PI;
                if (name == "e") return Math.E;
                Skip();
                if (!Take('(')) throw new FormatException($"Fonction inconnue : {name}.");
                var argument = Sum(); Skip();
                if (!Take(')')) throw new FormatException("Parenthèse fermante manquante.");
                return name switch
                {
                    "sin" => Math.Sin(argument), "cos" => Math.Cos(argument), "tan" => Math.Tan(argument),
                    "asin" => Math.Asin(argument), "acos" => Math.Acos(argument), "atan" => Math.Atan(argument),
                    "sinh" => Math.Sinh(argument), "cosh" => Math.Cosh(argument), "tanh" => Math.Tanh(argument),
                    "exp" => Math.Exp(argument), "ln" => Math.Log(argument), "log" => Math.Log10(argument),
                    "sqrt" => Math.Sqrt(argument), "cbrt" => Math.Cbrt(argument), "abs" => Math.Abs(argument),
                    "floor" => Math.Floor(argument), "ceil" => Math.Ceiling(argument), "round" => Math.Round(argument),
                    _ => throw new FormatException($"Fonction non prise en charge : {name}."),
                };
            }
            throw new FormatException("Valeur ou variable x attendue.");
        }

        private double Number()
        {
            Skip(); var start = _index; var exponent = false;
            while (_index < _text.Length)
            {
                var c = _text[_index];
                if (char.IsDigit(c) || c is '.' or ',') { _index++; continue; }
                if ((c is 'e' or 'E') && !exponent)
                {
                    exponent = true; _index++;
                    if (_index < _text.Length && _text[_index] is '+' or '-') _index++;
                    continue;
                }
                break;
            }
            var raw = _text[start.._index].Replace(',', '.');
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                throw new FormatException("Nombre invalide.");
            return value;
        }

        private void Skip() { while (_index < _text.Length && char.IsWhiteSpace(_text[_index])) _index++; }
        private bool StartsPrimary()
        {
            Skip();
            if (_index >= _text.Length) return false;
            var c = _text[_index];
            return c == '(' || char.IsLetter(c) || char.IsDigit(c) || c == '.' || c == ',';
        }
        private bool Take(char c)
        {
            Skip(); if (_index >= _text.Length || _text[_index] != c) return false;
            _index++; return true;
        }
    }
}
