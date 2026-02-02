using System;
using System.Collections.Generic;
using System.Globalization;

namespace RcCapacitorCalc
{
	enum Mode { Charge = 1, Discharge = 2 }

	static class Si
	{
		// SI prefix factors
		private static readonly Dictionary<string, double> Prefix = new(StringComparer.OrdinalIgnoreCase)
		{
			["p"] = 1e-12,
			["n"] = 1e-9,
			["u"] = 1e-6,   // allow u for µ
			["µ"] = 1e-6,
			["m"] = 1e-3,
			[""] = 1.0,
			["k"] = 1e3,
			["M"] = 1e6,
			["G"] = 1e9,
		};

		// Units we accept (base SI)
		// Ohm, F, V, A, s
		public static double ParseWithUnit(string input, string expectedUnit)
		{
			// Examples: 470nF, 100kOhm, 0.3MOhm, 12V, 100ns
			// expectedUnit: "F", "Ohm", "V", "A", "s"
			input = input.Trim();

			// Replace comma decimal with dot if user types German style
			input = input.Replace(',', '.');

			// Find numeric prefix part
			int i = 0;
			while (i < input.Length && (char.IsDigit(input[i]) || input[i] == '.' || input[i] == '-' || input[i] == '+'))
				i++;

			if (i == 0) throw new FormatException("Kein Zahlenwert gefunden.");

			string numberPart = input[..i];
			string rest = input[i..].Trim();

			if (!double.TryParse(numberPart, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
				throw new FormatException("Zahlenwert konnte nicht gelesen werden.");

			// Extract SI prefix (optional) + unit
			// Unit might be "Ohm" or "Ω" too
			rest = rest.Replace("Ω", "Ohm", StringComparison.OrdinalIgnoreCase);

			// Special case: if rest starts with expected unit directly => prefix is empty
			string prefix = "";
			string unitPart = rest;

			if (!rest.StartsWith(expectedUnit, StringComparison.OrdinalIgnoreCase))
			{
				// take first character as prefix if it matches table AND the remainder matches unit
				if (rest.Length >= 2)
				{
					string possiblePrefix1 = rest[..1];
					string possibleUnit1 = rest[1..];

					if (Prefix.ContainsKey(possiblePrefix1) &&
						possibleUnit1.Equals(expectedUnit, StringComparison.OrdinalIgnoreCase))
					{
						prefix = possiblePrefix1;
						unitPart = possibleUnit1;
					}
					else
					{
						// also allow "da" etc? not needed here. Keep it strict.
					}
				}
			}

			if (!unitPart.Equals(expectedUnit, StringComparison.OrdinalIgnoreCase))
				throw new FormatException($"Einheit passt nicht. Erwartet: {expectedUnit} (z.B. 100k{expectedUnit})");

			double factor = Prefix[prefix];
			return value * factor;
		}

		public static string Format(double value, string unit)
		{
			// Auto-pick prefix for readable output
			// Keep it simple: choose a prefix that puts value into [1..1000)
			string[] order = { "p", "n", "u", "m", "", "k", "M", "G" };
			double[] factors = { 1e-12, 1e-9, 1e-6, 1e-3, 1, 1e3, 1e6, 1e9 };

			double abs = Math.Abs(value);
			if (abs == 0) return $"0 {unit}";

			int best = 4; // default ""
			for (int idx = 0; idx < factors.Length; idx++)
			{
				double scaled = abs / factors[idx];
				if (scaled >= 1 && scaled < 1000)
				{
					best = idx;
					break;
				}
			}

			double outVal = value / factors[best];
			string p = order[best];
			if (p == "u") p = "µ"; // nicer print

			return $"{outVal:0.###} {p}{unit}";
		}
	}

	static class Rc
	{
		public static double Tau(double rOhm, double cFarad) => rOhm * cFarad;

		// CHARGE
		public static double UcCharge(double uSupply, double t, double tau)
			=> uSupply * (1.0 - Math.Exp(-t / tau));

		public static double ICharge(double uSupply, double rOhm, double t, double tau)
			=> (uSupply / rOhm) * Math.Exp(-t / tau);

		// DISCHARGE
		public static double UcDischarge(double u0, double t, double tau)
			=> u0 * Math.Exp(-t / tau);

		public static double IDischarge(double u0, double rOhm, double t, double tau)
			=> (u0 / rOhm) * Math.Exp(-t / tau);

		// Time to reach fraction p of final (charge) or initial (discharge)
		// charge: p in (0..1) => Uc = p*U
		public static double TimeToChargeFraction(double tau, double p)
		{
			if (p <= 0 || p >= 1) throw new ArgumentOutOfRangeException(nameof(p), "p muss zwischen 0 und 1 liegen.");
			return -tau * Math.Log(1.0 - p);
		}

		// discharge: p in (0..1) => Uc = p*U0
		public static double TimeToDischargeFraction(double tau, double p)
		{
			if (p <= 0 || p >= 1) throw new ArgumentOutOfRangeException(nameof(p), "p muss zwischen 0 und 1 liegen.");
			return -tau * Math.Log(p);
		}
	}

	class Program
	{
		static void Main()
		{
			Console.OutputEncoding = System.Text.Encoding.UTF8;
			Console.WriteLine("RC-Kondensator Rechner (Laden/Entladen)");
			Console.WriteLine("--------------------------------------");
			Console.WriteLine("Eingabe-Beispiele: 470nF, 100kOhm, 0.3MOhm, 12V, 100ns");
			Console.WriteLine();

			while (true)
			{
				try
				{
					Console.WriteLine("Modus wählen: 1 = Laden, 2 = Entladen, 0 = Ende");
					string m = Console.ReadLine()?.Trim() ?? "";
					if (m == "0") return;

					if (!int.TryParse(m, out int mi) || (mi != 1 && mi != 2))
					{
						Console.WriteLine("Ungültige Auswahl.\n");
						continue;
					}
					Mode mode = (Mode)mi;

					Console.WriteLine("\nWas willst du berechnen?");
					Console.WriteLine("1 = Zeitkonstante τ (aus R und C)");
					Console.WriteLine("2 = 'vollständig' Lade-/Entladezeit (Standard: 5·τ) oder Zeit bis Prozent");
					Console.WriteLine("3 = Momentanwerte Uc(t) und I(t)");
					Console.WriteLine("4 = Unbekanntes R oder C aus τ berechnen");
					Console.WriteLine("0 = zurück");
					string csel = Console.ReadLine()?.Trim() ?? "";
					if (csel == "0") { Console.WriteLine(); continue; }

					switch (csel)
					{
						case "1":
							CalcTau();
							break;
						case "2":
							CalcDuration(mode);
							break;
						case "3":
							CalcInstant(mode);
							break;
						case "4":
							CalcFromTau();
							break;
						default:
							Console.WriteLine("Ungültige Auswahl.\n");
							break;
					}
				}
				catch (Exception ex)
				{
					Console.WriteLine($"Fehler: {ex.Message}\n");
				}
			}
		}

		static void CalcTau()
		{
			Console.Write("R eingeben (z.B. 100kOhm): ");
			double r = Si.ParseWithUnit(ReadNonEmpty(), "Ohm");
			Console.Write("C eingeben (z.B. 470nF): ");
			double c = Si.ParseWithUnit(ReadNonEmpty(), "F");

			double tau = Rc.Tau(r, c);
			Console.WriteLine($"τ = R·C = {Si.Format(tau, "s")}\n");
		}

		static void CalcDuration(Mode mode)
		{
			Console.Write("R eingeben (z.B. 100kOhm): ");
			double r = Si.ParseWithUnit(ReadNonEmpty(), "Ohm");
			Console.Write("C eingeben (z.B. 470nF): ");
			double c = Si.ParseWithUnit(ReadNonEmpty(), "F");

			double tau = Rc.Tau(r, c);
			Console.WriteLine($"Zeitkonstante τ = {Si.Format(tau, "s")}");

			Console.WriteLine("Zeit-Berechnung: 1 = Standard 'vollständig' (5·τ), 2 = bis Prozent");
			string sel = ReadNonEmpty();

			if (sel == "1")
			{
				double t = 5.0 * tau;
				Console.WriteLine($"t ≈ 5·τ = {Si.Format(t, "s")} (≈99,3%)\n");
				return;
			}

			if (sel == "2")
			{
				Console.Write("Prozent eingeben (z.B. 99 oder 10): ");
				string pStr = ReadNonEmpty().Replace(',', '.');
				if (!double.TryParse(pStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double percent))
					throw new FormatException("Prozent konnte nicht gelesen werden.");
				double p = percent / 100.0;

				double t = (mode == Mode.Charge)
					? Rc.TimeToChargeFraction(tau, p)
					: Rc.TimeToDischargeFraction(tau, p);

				Console.WriteLine($"t = {Si.Format(t, "s")}\n");
				return;
			}

			Console.WriteLine("Ungültige Auswahl.\n");
		}

		static void CalcInstant(Mode mode)
		{
			Console.Write("R eingeben (z.B. 100kOhm): ");
			double r = Si.ParseWithUnit(ReadNonEmpty(), "Ohm");
			Console.Write("C eingeben (z.B. 470nF): ");
			double c = Si.ParseWithUnit(ReadNonEmpty(), "F");
			Console.Write("Zeit t eingeben (z.B. 2ms): ");
			double t = Si.ParseWithUnit(ReadNonEmpty(), "s");

			double tau = Rc.Tau(r, c);

			if (mode == Mode.Charge)
			{
				Console.Write("Versorgungsspannung U eingeben (z.B. 12V): ");
				double u = Si.ParseWithUnit(ReadNonEmpty(), "V");

				double uc = Rc.UcCharge(u, t, tau);
				double i = Rc.ICharge(u, r, t, tau);

				Console.WriteLine($"Uc(t) = {Si.Format(uc, "V")}");
				Console.WriteLine($"I(t)  = {Si.Format(i, "A")}");
				Console.WriteLine($"I(0)  = {Si.Format(u / r, "A")}\n");
			}
			else
			{
				Console.Write("Startspannung U0 eingeben (z.B. 12V): ");
				double u0 = Si.ParseWithUnit(ReadNonEmpty(), "V");

				double uc = Rc.UcDischarge(u0, t, tau);
				double i = Rc.IDischarge(u0, r, t, tau);

				Console.WriteLine($"Uc(t) = {Si.Format(uc, "V")}");
				Console.WriteLine($"I(t)  = {Si.Format(i, "A")}");
				Console.WriteLine($"I(0)  = {Si.Format(u0 / r, "A")}\n");
			}
		}

		static void CalcFromTau()
		{
			Console.Write("τ eingeben (z.B. 100ns): ");
			double tau = Si.ParseWithUnit(ReadNonEmpty(), "s");

			Console.WriteLine("Was ist gegeben? 1 = R gegeben -> C berechnen, 2 = C gegeben -> R berechnen");
			string sel = ReadNonEmpty();

			if (sel == "1")
			{
				Console.Write("R eingeben (z.B. 10kOhm): ");
				double r = Si.ParseWithUnit(ReadNonEmpty(), "Ohm");
				double c = tau / r;
				Console.WriteLine($"C = τ / R = {Si.Format(c, "F")}\n");
				return;
			}

			if (sel == "2")
			{
				Console.Write("C eingeben (z.B. 150nF): ");
				double c = Si.ParseWithUnit(ReadNonEmpty(), "F");
				double r = tau / c;
				Console.WriteLine($"R = τ / C = {Si.Format(r, "Ohm")}\n");
				return;
			}

			Console.WriteLine("Ungültige Auswahl.\n");
		}

		static string ReadNonEmpty()
		{
			while (true)
			{
				string s = Console.ReadLine() ?? "";
				s = s.Trim();
				if (s.Length > 0) return s;
			}
		}
	}
}
