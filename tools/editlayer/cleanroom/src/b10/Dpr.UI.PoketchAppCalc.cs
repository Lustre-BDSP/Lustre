// Clean-room implementation of Dpr.UI.PoketchAppCalc.ExecuteCalc and Dpr.UI.PoketchAppCalc.UpdateNumberImage, written only
// from the clean-room batch 10 spec and its interface

namespace Dpr.UI
{
    public partial class PoketchAppCalc
    {
        /// <summary>
        /// Applies one pending calculator operation to the running value, rebuilds and trims the display string, redraws the
        /// digits, handles the error display or the cry for a fresh result, then re-reads the running value from the display.
        /// </summary>
        private void ExecuteCalc(System.Decimal num, global::Dpr.UI.PoketchAppCalc.CalcCode code)
        {
            // Decimal overflow (OverflowException) propagates out, as shipped.
            switch (code)
            {
                case global::Dpr.UI.PoketchAppCalc.CalcCode.Act_Plus:
                    _currentNum = _currentNum + num;
                    _isVoisePlayed = false;
                    break;
                case global::Dpr.UI.PoketchAppCalc.CalcCode.Act_Minus:
                    _currentNum = _currentNum - num;
                    _isVoisePlayed = false;
                    break;
                case global::Dpr.UI.PoketchAppCalc.CalcCode.Act_Mul:
                    _currentNum = _currentNum * num;
                    _isVoisePlayed = false;
                    break;
                case global::Dpr.UI.PoketchAppCalc.CalcCode.Act_Div:
                    if (num == 0m)
                    {
                        _isError = true;
                    }
                    else
                    {
                        _currentNum = ConsoleQuotient(_currentNum, num);
                    }
                    _isVoisePlayed = false;
                    break;
                case global::Dpr.UI.PoketchAppCalc.CalcCode.CalcCode_Null:
                    // Shipped quirk: a plain number entry does not reset _isVoisePlayed.
                    _currentNum = num;
                    break;
                default:
                    break;
            }

            _dispNumString = _currentNum.ToString(TargetCulture);
            _targetNum = num;

            // Shipped: culture-sensitive string overloads of IndexOf / EndsWith.
            if (_dispNumString.IndexOf(".") >= 0 && !_isError)
            {
                while (_dispNumString.Length > 1)
                {
                    if (_dispNumString.EndsWith("0"))
                    {
                        _dispNumString = _dispNumString.Substring(0, _dispNumString.Length - 1);
                    }
                    else if (_dispNumString.EndsWith("."))
                    {
                        // Removing the point ends the trimming.
                        _dispNumString = _dispNumString.Substring(0, _dispNumString.Length - 1);
                        break;
                    }
                    else
                    {
                        break;
                    }
                }

                if (_dispNumString.Length >= _maxDigit)
                {
                    bool onlyZeroPointMinus = true;
                    for (int i = 0; i < _maxDigit; i++)
                    {
                        char c = _dispNumString[i];
                        if (c != '0' && c != '.' && c != '-')
                        {
                            onlyZeroPointMinus = false;
                            break;
                        }
                    }

                    if (onlyZeroPointMinus)
                    {
                        _dispNumString = _dispNumString.Substring(0, _maxDigit);
                        _currentNum = 0m;
                    }
                }
            }

            if (!_isError)
            {
                _isError = !UpdateNumberImage();
            }

            if (_isError)
            {
                // Shipped: ResetNumber leaves _isError and _isVoisePlayed as they are.
                SetErrorDisp();
                ResetNumber();
            }
            else if (!_isVoisePlayed)
            {
                PlayPokemonVoice(_currentNum);
                _isVoisePlayed = true;
            }

            // Shipped quirk: the running value is cut to the precision of the (at most ten) displayed characters.
            string shown = _dispNumString.Length > _maxDigit ? _dispNumString.Substring(0, _maxDigit) : _dispNumString;
            System.Decimal parsed;
            if (System.Decimal.TryParse(shown, DecimalNumberStyles, TargetCulture, out parsed))
            {
                _currentNum = parsed;
            }
        }

        /// <summary>
        /// Draws _dispNumString with the digit images (slot 0 is the rightmost) and returns whether it fits the display.
        /// For a negative number the minus signs are stripped and a single leading "-" is put back after drawing.
        /// </summary>
        private bool UpdateNumberImage()
        {
            if (string.IsNullOrEmpty(_dispNumString))
            {
                return false;
            }

            System.Decimal value;
            if (!System.Decimal.TryParse(_dispNumString, DecimalNumberStyles, TargetCulture, out value))
            {
                return false;
            }

            bool isNegative = value < 0m;
            int budget = _maxDigit;
            if (isNegative)
            {
                value = -value;
                budget = _maxDigit - 1; // one slot reserved for the minus sign
            }

            _dispNumString = _dispNumString.Replace("-", "");

            // Shipped: culture-sensitive string search for the point.
            int pointIndex = _dispNumString.IndexOf(".");
            string integerPart;
            string fractionPart = "";
            bool hasFraction = false;

            if (pointIndex >= 1 && pointIndex <= budget - 2)
            {
                integerPart = _dispNumString.Substring(0, pointIndex);
                int cappedLength = _dispNumString.Length > budget ? budget : _dispNumString.Length;
                int fractionLength = cappedLength - integerPart.Length - 1;
                if (budget - 2 < fractionLength)
                {
                    fractionLength = budget - 2;
                }

                if (fractionLength > 0)
                {
                    fractionPart = _dispNumString.Substring(pointIndex + 1, fractionLength);
                    hasFraction = true;
                }
                // Shipped quirk: an empty fraction draws no point either.
            }
            else
            {
                // Shipped quirk: a point at position 0 is not a decimal point; the whole string is the integer part.
                integerPart = pointIndex >= 1 ? _dispNumString.Substring(0, pointIndex) : _dispNumString;
            }

            if (integerPart.Length > budget)
            {
                return false;
            }

            ClearNumDisp();

            int integerStartSlot = 0;
            if (hasFraction)
            {
                ulong fractionValue;
                if (!System.UInt64.TryParse(fractionPart, ULongNumberStyles, TargetCulture, out fractionValue))
                {
                    // Shipped quirk: fails after the display was already cleared.
                    return false;
                }

                global::Dpr.UI.PoketchWindow.SetNumImage(fractionValue, fractionPart.Length, _numImage, _numSprite, 0);
                global::UnityEngine.UI.Image pointImage = _numImage[fractionPart.Length];
                pointImage.enabled = true;
                pointImage.sprite = _numSprite[(int)global::Dpr.UI.PoketchAppCalc.CalcCode.Num_Point];
                integerStartSlot = fractionPart.Length + 1;
            }

            global::Dpr.UI.PoketchWindow.SetNumImage((ulong)value, integerPart.Length, _numImage, _numSprite, integerStartSlot);

            if (isNegative)
            {
                int minusSlot = hasFraction
                    ? integerPart.Length + fractionPart.Length + 1
                    : integerPart.Length;
                global::UnityEngine.UI.Image minusImage = _numImage[minusSlot];
                minusImage.enabled = true;
                minusImage.sprite = _numSprite[(int)global::Dpr.UI.PoketchAppCalc.CalcCode.Act_Minus];
                _dispNumString = string.Concat("-", _dispNumString);
            }

            return true;
        }

        // dividend / divisor as the calculator gets it on the console. The runtime there rounds the last
        // digit of a quotient wrongly for some long divisors, and since the calculator goes on with all
        // digits of a result, the player can see it: 1 / 3 = * 6 = / = = has to end in a plain 0.5.
        private static decimal ConsoleQuotient(decimal dividend, decimal divisor)
        {
            // Also throws for a divisor of 0 and for a quotient that is too large.
            decimal ordinary = dividend / divisor;

            int[] divisorBits = decimal.GetBits(divisor);
            if (divisorBits[2] == 0)
                return ordinary;

            int[] dividendBits = decimal.GetBits(dividend);
            var numerator = CoefficientOf(dividendBits);
            var denominator = CoefficientOf(divisorBits);
            int scaleGap = ScaleOf(divisorBits) - ScaleOf(dividendBits);
            var coefficientLimit = global::System.Numerics.BigInteger.One << 96;

            // As many decimals as the 96 bits can hold. The power of ten never gets negative: with it at 0
            // the quotient is below 2^32 because the divisor is so long, and the search ends there at the latest.
            for (int scale = 28; scale >= 0; scale--)
            {
                var scaled = numerator * global::System.Numerics.BigInteger.Pow(10, scale + scaleGap);
                var quotient = global::System.Numerics.BigInteger.DivRem(scaled, denominator, out var remainder);
                if (quotient >= coefficientLimit)
                    continue;

                if (remainder.IsZero)
                    return ordinary;

                if (ConsoleRoundsUp(remainder, denominator, !quotient.IsEven))
                    quotient += 1;
                if (quotient >= coefficientLimit)
                    return ordinary;

                while (scale > 0 && (quotient % 10).IsZero)
                {
                    quotient /= 10;
                    scale--;
                }

                bool negative = (dividendBits[3] ^ divisorBits[3]) < 0;
                return new decimal(
                    unchecked((int)WordOf(quotient, 0)),
                    unchecked((int)WordOf(quotient, 1)),
                    unchecked((int)WordOf(quotient, 2)),
                    negative,
                    (byte)scale);
            }

            return ordinary;
        }

        // Whether the console raises the last digit, given what the division left over. The right question
        // is whether twice the remainder exceeds the divisor (or equals it, with an odd last digit). The
        // console asks it in 32-bit pieces and loses a carry and part of the lower pieces on the way.
        // Those slips are wanted here, do not repair them.
        private static bool ConsoleRoundsUp(global::System.Numerics.BigInteger remainder, global::System.Numerics.BigInteger divisor, bool lastDigitOdd)
        {
            const uint topBit = 0x80000000u;

            int shift = 0;
            for (uint top = WordOf(divisor, 2); (top & topBit) == 0; top <<= 1)
                shift++;
            divisor <<= shift;
            remainder <<= shift;

            uint low = WordOf(remainder, 0);
            uint middle = WordOf(remainder, 1);
            uint high = WordOf(remainder, 2);
            if (high >= topBit)
                return true;

            // Slip one: a piece of exactly 2^31 hands no carry on.
            uint twiceLow = unchecked(low * 2);
            uint twiceMiddle = unchecked(middle * 2) + (low > topBit ? 1u : 0u);
            uint twiceHigh = high * 2 + (middle > topBit ? 1u : 0u);

            uint divisorHigh = WordOf(divisor, 2);
            if (twiceHigh != divisorHigh)
                return twiceHigh > divisorHigh;

            uint divisorMiddle = WordOf(divisor, 1);
            if (twiceMiddle > divisorMiddle)
                return true;

            // Slip two: the outcome for the low piece, 1 or 0, is compared with the middle piece itself
            // instead of being used when the middle pieces are equal.
            uint divisorLow = WordOf(divisor, 0);
            bool lowPieceUp = twiceLow > divisorLow || (twiceLow == divisorLow && lastDigitOdd);
            uint lowOutcome = divisorMiddle != 0 && lowPieceUp ? 1u : 0u;
            return twiceMiddle == lowOutcome;
        }

        // The digits of a decimal as a whole number, from its GetBits.
        private static global::System.Numerics.BigInteger CoefficientOf(int[] bits)
        {
            global::System.Numerics.BigInteger value = unchecked((uint)bits[2]);
            value = (value << 32) + unchecked((uint)bits[1]);
            return (value << 32) + unchecked((uint)bits[0]);
        }

        // How many of these digits are behind the point.
        private static int ScaleOf(int[] bits)
        {
            return (bits[3] >> 16) & 0xFF;
        }

        // One 32-bit piece of a number that is not negative, 0 being the lowest.
        private static uint WordOf(global::System.Numerics.BigInteger value, int index)
        {
            return (uint)((value >> (32 * index)) & uint.MaxValue);
        }
    }
}
