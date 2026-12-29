using System.Globalization;

namespace Lumaris.Services;

/// Évaluateur d'expression — port du NSExpression de ToolsView.swift :
/// + − × ÷ % ( ) π √, nombres décimaux, parenthèses. Descente récursive.
public static class CalcEval
{
    public static bool TryEvaluate(string expr, out double result)
    {
        result = 0;
        var s = expr
            .Replace(",", ".").Replace("×", "*").Replace("÷", "/").Replace("−", "-")
            .Replace("π", "3.141592653589793");
        // √(x) → sqrt(x) : on gère √ comme fonction préfixe.
        var p = new Parser(s);
        try
        {
            var v = p.ParseExpr();
            p.SkipWs();
            if (!p.AtEnd) return false;
            if (!double.IsFinite(v)) return false;
            result = v;
            return true;
        }
        catch { return false; }
    }

    private sealed class Parser
    {
        private readonly string _s;
        private int _i;
        public Parser(string s) { _s = s; }
        public bool AtEnd => _i >= _s.Length;
        public void SkipWs() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }

        public double ParseExpr()
        {
            var v = ParseTerm();
            while (true)
            {
                SkipWs();
                if (Match('+')) v += ParseTerm();
                else if (Match('-')) v -= ParseTerm();
                else return v;
            }
        }

        private double ParseTerm()
        {
            var v = ParseFactor();
            while (true)
            {
                SkipWs();
                if (Match('*')) v *= ParseFactor();
                else if (Match('/')) v /= ParseFactor();
                else if (Match('%'))
                {
                    // A trailing % is the familiar calculator percentage
                    // operator (50% = 0.5). Keep infix modulo available when
                    // another value follows (50%7 = 1).
                    SkipWs();
                    if (AtEnd || _s[_i] is '+' or '-' or '*' or '/' or ')') v /= 100;
                    else v %= ParseFactor();
                }
                else return v;
            }
        }

        private double ParseFactor()
        {
            SkipWs();
            if (Match('('))
            {
                var v = ParseExpr();
                SkipWs();
                if (!Match(')')) throw new FormatException("(");
                return v;
            }
            if (Match('-')) return -ParseFactor();
            if (Match('+')) return ParseFactor();
            if (Match('√'))
            {
                SkipWs();
                double arg;
                if (Match('('))
                {
                    arg = ParseExpr();
                    SkipWs();
                    if (!Match(')')) throw new FormatException("√(");
                }
                else arg = ParseFactor();
                return Math.Sqrt(arg);
            }
            return ParseNumber();
        }

        private double ParseNumber()
        {
            SkipWs();
            var start = _i;
            while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.' || _s[_i] == 'e' || _s[_i] == 'E'
                   || ((_s[_i] == '+' || _s[_i] == '-') && _i > start && (_s[_i - 1] == 'e' || _s[_i - 1] == 'E'))))
                _i++;
            if (_i == start) throw new FormatException("nombre attendu");
            if (!double.TryParse(_s[start.._i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                throw new FormatException("nombre invalide");
            return v;
        }

        private bool Match(char c)
        {
            SkipWs();
            if (_i < _s.Length && _s[_i] == c) { _i++; return true; }
            return false;
        }
    }
}
