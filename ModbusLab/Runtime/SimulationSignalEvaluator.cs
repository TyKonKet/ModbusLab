using System.Globalization;
using ModbusLab.Models;

namespace ModbusLab.Runtime;

public static class SimulationSignalEvaluator
{
    public static double Evaluate(
        SimulationRule rule,
        long elapsedMs,
        long hitIndex,
        int offset,
        Random? random = null,
        bool advanceState = false)
    {
        var min = Math.Min(rule.Minimum, rule.Maximum);
        var max = Math.Max(rule.Minimum, rule.Maximum);
        var period = Math.Max(1, rule.PeriodMs);
        var phasedElapsed = Math.Max(0, elapsedMs + rule.PhaseOffsetMs);

        return rule.Mode switch
        {
            SimulationMode.Counter => EvaluateCounter(rule, min, max, hitIndex, offset, advanceState),
            SimulationMode.Sine => min + (Math.Sin((phasedElapsed / (double)period * Math.Tau) + offset) + 1) / 2 * (max - min),
            SimulationMode.Random => NextRandom(random, min, max),
            SimulationMode.Toggle => ((phasedElapsed / period) + offset) % 2 == 0 ? 0 : 1,
            SimulationMode.Constant => min,
            SimulationMode.Ramp => EvaluateRamp(rule, min, max, hitIndex, offset, advanceState),
            SimulationMode.SquareWave => EvaluateSquare(rule, min, max, phasedElapsed),
            SimulationMode.Pulse => phasedElapsed % period < Math.Clamp(rule.PulseWidthMs, 0, period) ? max : min,
            SimulationMode.Sawtooth => min + (phasedElapsed % period) / (double)period * (max - min),
            SimulationMode.Noise => rule.BaseValue + NextRandom(random, -Math.Abs(rule.NoiseAmplitude), Math.Abs(rule.NoiseAmplitude)),
            _ => 0
        };
    }

    public static string FormatValue(double value)
    {
        return value.ToString("G7", CultureInfo.CurrentCulture);
    }

    private static double EvaluateCounter(SimulationRule rule, double min, double max, long hitIndex, int offset, bool advanceState)
    {
        if (!advanceState)
        {
            var step = rule.Step == 0 ? 1 : rule.Step;
            var span = Math.Max(step, max - min + step);
            var normalized = ((hitIndex * step) + offset) % span;
            return Math.Min(max, min + normalized);
        }

        if (rule.CurrentValue == 0)
        {
            rule.CurrentValue = min;
        }

        var value = rule.CurrentValue + offset;
        rule.CurrentValue += rule.Step == 0 ? 1 : rule.Step;
        if (rule.CurrentValue > max)
        {
            rule.CurrentValue = min;
        }

        return value;
    }

    private static double EvaluateRamp(SimulationRule rule, double min, double max, long hitIndex, int offset, bool advanceState)
    {
        var step = Math.Max(0.000001, Math.Abs(rule.Step == 0 ? 1 : rule.Step));
        if (!advanceState)
        {
            var span = Math.Max(step, max - min);
            var periodSteps = Math.Max(1, (long)Math.Ceiling(span / step));
            var position = (hitIndex + offset) % (periodSteps * 2);
            var rising = position <= periodSteps;
            var distance = rising ? position * step : (periodSteps * 2 - position) * step;
            return Math.Clamp(min + distance, min, max);
        }

        if (rule.CurrentValue == 0)
        {
            rule.CurrentValue = min;
            rule.CurrentDirection = 1;
        }

        var value = rule.CurrentValue + offset * step * rule.CurrentDirection;
        rule.CurrentValue += step * rule.CurrentDirection;
        if (rule.CurrentValue >= max)
        {
            rule.CurrentValue = max;
            rule.CurrentDirection = -1;
        }
        else if (rule.CurrentValue <= min)
        {
            rule.CurrentValue = min;
            rule.CurrentDirection = 1;
        }

        return Math.Clamp(value, min, max);
    }

    private static double EvaluateSquare(SimulationRule rule, double min, double max, long elapsedMs)
    {
        var period = Math.Max(1, rule.PeriodMs);
        var duty = Math.Clamp(rule.DutyCyclePercent, 0, 100) / 100d;
        return elapsedMs % period < period * duty ? max : min;
    }

    private static double NextRandom(Random? random, double min, double max)
    {
        var source = random ?? Random.Shared;
        return source.NextDouble() * (max - min) + min;
    }
}
