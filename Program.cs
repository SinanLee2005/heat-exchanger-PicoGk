using PicoGK;
using ConsoleApp;
namespace MainSpace
{
    class Program
    {
        static void Main()
        {
            Library.Go(1f, myHeat.Task);
        }
    }
}

