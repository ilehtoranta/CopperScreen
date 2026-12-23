using CopperScreen;
using System.Globalization;

internal static class DirectCommand
{
    private sealed class DiagnosticHandler() : DelegatingHandler(new HttpClientHandler())
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
        {
            var response=await base.SendAsync(request,cancel);
            if(!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"HTTP {(int)response.StatusCode}");
                if((int)response.StatusCode==400)
                {
                    using var json=System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
                    var err=json.RootElement.GetProperty("error");
                    foreach(var name in new[]{"code","param","message"})
                        if(err.TryGetProperty(name,out var value) && CopperScreenGameLongplay.ValidText(value.ToString(),500))
                            Console.WriteLine(value.ToString());
                }
            }
            return response;
        }
    }

    internal static async Task<int> Run(string[] args)
    {
        bool astra=args.LastOrDefault()=="--astra";
        if(astra) args=args[..^1];
        bool reviewTotal=args.LastOrDefault()=="--review-total";
        if(reviewTotal) args=args[..^1];
        string? setup=args.Length==11 && args[0]=="--direct-recall" && args[^2]=="--setup-only" ? args[^1] : null;
        if(setup!=null) args=args[..^2];
        bool semantic=args[0]!="--direct",practice=args[0]=="--direct-practice";
        bool chain=semantic && args.Length==9;
        if(args.Length!=(chain?9:semantic?8:7) || !decimal.TryParse(args[6],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var amount))
            throw new ArgumentException("--direct|--direct-practice|--direct-recall <opening checkpoint> <objective> <output folder> <ROM> <disk> <total USD> [shared memory folder for practice or recall] [verified prerequisite objective] [--setup-only source-objective] [--review-total] [--astra]");
        var folder=Path.GetFullPath(args[3]);
        Directory.CreateDirectory(folder);
        var path=Path.Combine(folder,"direct.game-longplay");
        using var lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        bool resume=File.Exists(path);
        var saved=GameLongplayCheckpoint.Read(resume?path:args[1]);
        if(reviewTotal && (!resume || practice || saved.Journal.Knowledge is not {Reviewing:true,Practice:false} ||
            saved.Journal.Reasoning is not {SpendingUsd:not null,Outstanding:null,Uncertain:false}))
            throw new InvalidOperationException("Expected a pending forward review with settled usage.");
        bool firstLeg=setup!=null && (!resume || saved.Journal.Goal==args[8]);
        string activeGoal=firstLeg || chain && !resume ? args[8] : args[2];
        if(!CopperScreenGameLongplay.ValidText(activeGoal,700) || !CopperScreenGameLongplay.ValidText(args[2],700) || saved.Journal.Learning!=null ||
           (resume ? saved.Journal.Direct==null || semantic!=(saved.Journal.Knowledge!=null) ||
              semantic && saved.Journal.Knowledge!.Practice!=practice || saved.Journal.Goal!=activeGoal ||
              !reviewTotal && (saved.Journal.Reasoning?.SpendingUsd!=amount || saved.Journal.Reasoning.PreviousUsd!=0) :
              saved.Journal.Reasoning!=null || saved.Journal.Requests!=0 || saved.Journal.Direct!=null))
            throw new InvalidOperationException("Incompatible direct recording or grant.");
        saved=saved with {Journal=saved.Journal with {Goal=activeGoal}};
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[4],args[5]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
        game.RestoreJournal(saved.Journal.Steps,default);
        if(semantic) game.UseKnowledge(Path.GetFullPath(args[7]),practice);
        game.Budget.AttachLedger();
        var model=astra ? CopperScreenAiStartup.LongplayModel : "gpt-6-luna";
        if(!resume) game.Budget.StartNavigationBudget(amount,model);
        else if(saved.Journal.Reasoning?.PricingModel!=model) throw new InvalidOperationException("Keep the original model.");

        int last=-1;
        void Save()
        {
            game.Save(path,File.Exists(path));
            if(last==game.Steps.Count) return;
            last=game.Steps.Count;
            File.WriteAllBytes(Path.Combine(folder,$"{last:D3}.png"),game.Preview());
            Console.WriteLine($"{last} {game.Fields} fields, {game.Budget.Requests} calls. {game.Budget.Summary}");
        }
        game.Budget.Changed=Save;
        bool ConsumeTruncated()
        {
            var budget=game.Budget;
            if(budget.StorageFailed || budget.State is not {Outstanding:not null,Pending:null,Uncertain:false,ResponseId:not null} state ||
                budget.Usage is not {Reserved:0,Last:{Output:1800,EstimatedCost:not null} receipt} ||
                receipt.ResponseId!=state.ResponseId || receipt.Model!=model) return false;
            Console.WriteLine("Settled truncated response. No input applied.");
            budget.State=state with {Outstanding=null};
            budget.Persist();
            return true;
        }
        if(reviewTotal)
        {
            var budget=game.Budget;
            decimal remaining=decimal.Floor(100*(amount-budget.State!.PreviousUsd-budget.EstimatedUsd))/100;
            if(budget.Paused) budget.Authorize(budget.Limits,remaining);
            else if(budget.Ceiling+budget.State.PreviousUsd>amount)
                throw new InvalidOperationException("Review exceeds total allocation.");
        }
        if(resume) ConsumeTruncated();
        if(game.Budget.Paused) throw new InvalidOperationException("Grant paused.");
        using var http=new HttpClient(new DiagnosticHandler());
        var api=astra ? new CopperScreenAiStartup(http) : new CopperScreenAiStartup(http) {TrialModel=CopperScreenAiModels.GameHintOptions.Single(x=>x.Id=="gpt-6-luna")};
        if(api.TrialModel.Id!=model) throw new InvalidOperationException("Unexpected direct model.");
        Console.WriteLine($"Direct model {model}, USD {amount}");
        var key=new CopperScreenAiKeyVault("CopperScreen/OpenAI/ApiKey").Read()??throw new InvalidOperationException("Missing key.");
        using var stop=new CancellationTokenSource();
        Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stop.Cancel();};
        async Task<string> Play()
        {
            for(int i=0;;i++)
            {
                try { return await api.RunDirect(key,game,true,stop.Token); }
                catch(CopperScreenAiException) when(i<2)
                {
                    if(!ConsumeTruncated() || game.Budget.Paused) throw;
                }
            }
        }
        if(firstLeg)
        {
            if(!resume)
            {
                game.FollowSetup(setup!,stop.Token);
                Console.WriteLine($"Verified setup through {game.Fields} fields");
            }
            var outcome=await Play();
            Console.WriteLine(outcome);
            Console.WriteLine(game.Budget.Summary);
            if(game.Budget.Paused || !game.HasVerifiedPerformance) return 0;
            game.ContinueAfterRecall(args[2]);
        }
        else if(chain && practice && !resume) game.StartSection(args[2],stop.Token);
        else if(chain && !resume)
        {
            game.StartDirect();
            Console.WriteLine(game.FollowPerformance(true,stop.Token));
            game.ContinueAfterRecall(args[2]);
        }
        try { Console.WriteLine(await Play()); }
        finally { Console.WriteLine(game.Budget.Summary); }
        return 0;
    }
}