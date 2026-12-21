using CopperScreen;

internal static class NavigationCommand
{
    internal static async Task<int> Run(string[] args)
    {
        decimal amount=0;
        bool acknowledge=args.Length==6 && args[4]=="--acknowledge-incomplete";
        bool initial=args.Length==6 && args[4]=="--budget-usd";
        if(args.Length is <4 or >6 || args.Length>=5 && !initial && !acknowledge && args[4]!="--authorize-renewal" ||
            args.Length==6 && !acknowledge && !decimal.TryParse(args[5],System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,out amount))
            throw new ArgumentException("--navigation-practice|--navigation-performance <working checkpoint> <ROM> <disk> [--budget-usd USD | --authorize-renewal [USD] | --acknowledge-incomplete ID]");
        string path=Path.GetFullPath(args[1]);
        using var lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var saved=GameLongplayCheckpoint.Read(path);
        if(initial && (saved.Journal.Learning!=null || saved.Journal.Reasoning!=null))
            throw new InvalidOperationException("Initial allocation cannot replace an existing grant.");
        if(saved.Journal.Learning==null && (saved.Journal.Reasoning!=null || File.Exists(path+".episode")))
            throw new InvalidOperationException("Resume practice in the original mode.");
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[2],args[3]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
        game.Budget.AttachLedger();
        if(game.Budget.Paused && args.Length==4)
        {
            Console.WriteLine("Paused. Restore after explicit budget renewal or reconcile the outstanding request.");
            return 0;
        }
        game.RestoreJournal(saved.Journal.Steps,default,saved.Journal.Learning!=null && !saved.Journal.Practice);
        var learning=new CopperScreenGameLongplay.LearningRun(game,path,args[0]=="--navigation-practice");
        if(acknowledge) learning.AcknowledgeIncomplete(args[5]);
        else if(initial) game.Budget.StartNavigationBudget(amount);
        else if(args.Length>=5) game.Budget.Authorize(game.Budget.Limits,args.Length==6 ? amount : game.Budget.Limits.BudgetUsd);
        else game.Budget.StartNavigationBudget();
        using var http=new HttpClient();
        var api=new CopperScreenAiStartup(http) {TrialModel=CopperScreenAiModels.GameHintOptions.Single(x=>x.Id=="gpt-6-luna")};
        var key=new CopperScreenAiKeyVault("CopperScreen/OpenAI/ApiKey").Read()??throw new InvalidOperationException("Missing key.");
        using var stop=new CancellationTokenSource();
        Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stop.Cancel();};
        var result=await learning.Run(api.Coach(key,game.Budget),CopperScreenGameLongplay.MaxSteps,stop.Token);
        Console.WriteLine($"{result}. {game.Steps.Count} moves, {game.Fields} fields, estimated USD {game.Budget.State!.PreviousUsd+game.Budget.EstimatedUsd}");
        return 0;
    }
}