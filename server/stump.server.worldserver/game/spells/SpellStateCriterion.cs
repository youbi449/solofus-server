using System;

namespace Stump.Server.WorldServer.Game.Spells
{
    /// <summary>
    /// Evaluates the compact state expressions stored by the 2.73 SpellLevel
    /// datacenter (for example, HS!7&HS!19 or HS=56|HS=64).
    /// </summary>
    public static class SpellStateCriterion
    {
        public static bool TryEvaluate(string expression, Func<int, bool> hasState, out bool result)
        {
            result = false;
            if (hasState == null)
                return false;

            var normalized = (expression ?? string.Empty).Trim();
            if (normalized.Length == 0 || string.Equals(normalized, "null", StringComparison.OrdinalIgnoreCase))
            {
                result = true;
                return true;
            }

            try
            {
                var parser = new Parser(normalized, hasState);
                result = parser.Parse();
                return true;
            }
            catch (FormatException)
            {
                result = false;
                return false;
            }
            catch (OverflowException)
            {
                result = false;
                return false;
            }
        }

        public static bool ContainsRequiredState(string expression, int stateId)
        {
            var normalized = (expression ?? string.Empty).Trim();
            if (normalized.Length == 0 || string.Equals(normalized, "null", StringComparison.OrdinalIgnoreCase))
                return false;

            var position = 0;
            while (position < normalized.Length)
            {
                if (position + 2 <= normalized.Length
                    && normalized[position] == 'H'
                    && normalized[position + 1] == 'S')
                {
                    position += 2;
                    while (position < normalized.Length && char.IsWhiteSpace(normalized[position]))
                        position++;

                    if (position < normalized.Length && normalized[position] == '=')
                    {
                        position++;
                        while (position < normalized.Length && char.IsWhiteSpace(normalized[position]))
                            position++;

                        var start = position;
                        while (position < normalized.Length && char.IsDigit(normalized[position]))
                            position++;

                        int parsedState;
                        if (start < position && int.TryParse(normalized.Substring(start, position - start), out parsedState)
                            && parsedState == stateId)
                        {
                            return true;
                        }

                        continue;
                    }
                }

                position++;
            }

            return false;
        }

        private sealed class Parser
        {
            private readonly string m_expression;
            private readonly Func<int, bool> m_hasState;
            private int m_position;

            public Parser(string expression, Func<int, bool> hasState)
            {
                m_expression = expression;
                m_hasState = hasState;
            }

            public bool Parse()
            {
                var value = ParseOr();
                SkipWhitespace();
                if (m_position != m_expression.Length)
                    throw new FormatException("Unexpected state criterion token.");

                return value;
            }

            private bool ParseOr()
            {
                var value = ParseAnd();
                while (Consume('|'))
                    value = ParseAnd() || value;

                return value;
            }

            private bool ParseAnd()
            {
                var value = ParsePrimary();
                while (Consume('&'))
                    value = ParsePrimary() && value;

                return value;
            }

            private bool ParsePrimary()
            {
                SkipWhitespace();
                if (Consume('('))
                {
                    var value = ParseOr();
                    if (!Consume(')'))
                        throw new FormatException("Missing closing state criterion parenthesis.");

                    return value;
                }

                return ParseStateAtom();
            }

            private bool ParseStateAtom()
            {
                SkipWhitespace();
                if (!ConsumeText("HS"))
                    throw new FormatException("Expected HS state criterion.");

                var required = true;
                if (Consume('='))
                {
                    required = true;
                }
                else if (Consume('!'))
                {
                    required = false;
                }
                else
                {
                    throw new FormatException("Expected state criterion operator.");
                }

                var start = m_position;
                while (m_position < m_expression.Length && char.IsDigit(m_expression[m_position]))
                    m_position++;

                if (start == m_position)
                    throw new FormatException("Expected state id.");

                var stateId = int.Parse(m_expression.Substring(start, m_position - start));
                var hasState = m_hasState(stateId);
                return required ? hasState : !hasState;
            }

            private bool Consume(char value)
            {
                SkipWhitespace();
                if (m_position >= m_expression.Length || m_expression[m_position] != value)
                    return false;

                m_position++;
                return true;
            }

            private bool ConsumeText(string value)
            {
                SkipWhitespace();
                if (m_position + value.Length > m_expression.Length
                    || !string.Equals(m_expression.Substring(m_position, value.Length), value, StringComparison.Ordinal))
                {
                    return false;
                }

                m_position += value.Length;
                return true;
            }

            private void SkipWhitespace()
            {
                while (m_position < m_expression.Length && char.IsWhiteSpace(m_expression[m_position]))
                    m_position++;
            }
        }
    }
}
