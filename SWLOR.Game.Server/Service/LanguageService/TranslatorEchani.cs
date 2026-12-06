using System.Text;

namespace SWLOR.Game.Server.Service.LanguageService
{
    public class TranslatorEchani : ITranslator
    {
        public string Translate(string message)
        {
            var sb = new StringBuilder();

            foreach (var ch in message)
            {
                switch (ch)
                {
                    case 'a': sb.Append("e"); break;
                    case 'A': sb.Append("E"); break;

                    case 'b': sb.Append("v"); break;
                    case 'B': sb.Append("V"); break;

                    case 'c': sb.Append("s"); break;
                    case 'C': sb.Append("S"); break;

                    case 'd': sb.Append("r"); break;
                    case 'D': sb.Append("R"); break;

                    case 'e': sb.Append("ai"); break;
                    case 'E': sb.Append("Ai"); break;

                    case 'f': sb.Append("th"); break;
                    case 'F': sb.Append("Th"); break;

                    case 'g': sb.Append("k"); break;
                    case 'G': sb.Append("K"); break;

                    case 'h': sb.Append("sh"); break;
                    case 'H': sb.Append("Sh"); break;

                    case 'i': sb.Append("a"); break;
                    case 'I': sb.Append("A"); break;

                    case 'j': sb.Append("y"); break;
                    case 'J': sb.Append("Y"); break;

                    case 'k': sb.Append("q"); break;
                    case 'K': sb.Append("Q"); break;

                    case 'l': sb.Append("n"); break;
                    case 'L': sb.Append("N"); break;

                    case 'm': sb.Append("h"); break;
                    case 'M': sb.Append("H"); break;

                    case 'n': sb.Append("m"); break;
                    case 'N': sb.Append("M"); break;

                    case 'o': sb.Append("i"); break;
                    case 'O': sb.Append("I"); break;

                    case 'p': sb.Append("t"); break;
                    case 'P': sb.Append("T"); break;

                    case 'q': sb.Append("kr"); break;
                    case 'Q': sb.Append("Kr"); break;

                    case 'r': sb.Append("l"); break;
                    case 'R': sb.Append("L"); break;

                    case 's': sb.Append("z"); break;
                    case 'S': sb.Append("Z"); break;

                    case 't': sb.Append("d"); break;
                    case 'T': sb.Append("D"); break;

                    case 'u': sb.Append("eo"); break;
                    case 'U': sb.Append("Eo"); break;

                    case 'v': sb.Append("f"); break;
                    case 'V': sb.Append("F"); break;

                    case 'w': sb.Append("ha"); break;
                    case 'W': sb.Append("Ha"); break;

                    case 'x': sb.Append("sk"); break;
                    case 'X': sb.Append("Sk"); break;

                    case 'y': sb.Append("ie"); break;
                    case 'Y': sb.Append("Ie"); break;

                    case 'z': sb.Append("ch"); break;
                    case 'Z': sb.Append("Ch"); break;

                    default: sb.Append(ch); break;
                }
            }

            return sb.ToString();
        }
    }
}
