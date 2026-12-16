using System;
using System.Threading;

namespace DirectoryAtlas
{
    // Explicit diagnostic, excluded from the regression run. No prompt, directory or account
    // details are sent or printed. The normal desktop detection path runs local metadata checks.
    internal static class Verification
    {
        static void Main()
        {
            using(var cts=new CancellationTokenSource(TimeSpan.FromSeconds(55))) {
                foreach(var model in AgentBridge.Detect(cts.Token))
                    Console.WriteLine("{0}   {1}   {2}",model.Name,model.State,model.Version);
            }
        }
    }
}
