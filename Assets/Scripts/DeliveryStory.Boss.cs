using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using static DeliveryStoryView;

public sealed partial class DeliveryStory
{
    const float RaceSeconds = 110f;
    const float AttackLead = 1.35f;
    DeliveryBossRoute circuit;
    GateEntranceCast bossCast;
    GateEntranceCast opposingCast;
    int chapter, bossFines, savedMeals;
    OwnedTreasure[] savedTreasures;
    float raceTime, progress, carProgress, carSpeed, raceElapsed, nextAttack, attackAt;
    float shortcutAge;
    bool brakingFinished, shortcutUsed, attackRight, wasTouching;
    RectTransform bossUi;
    TMP_Text bossName, bossTask, bossCue;
    Image confidence;
    AudioSource bossMusic, raceSounds;
    AudioClip[] bossTracks;
    AudioClip warningSound, skidSound;
    string guideFormat, guideArrow;
    int guideDistance = -1;
    string currentCue;
    LineRenderer checkpoint, danger;
    Material raceMaterial;
    ParticleSystem smoke;

    internal void EnterBoss()
    {
        var engineering = GameObject.Find("engBuilding");
        var prefab = Resources.Load<GateEntranceCast>("GateEntranceCast");
        if (!engineering || !prefab)
        {
            view.Say("BossUnavailable",new Line[] {new("最終配送","找不到資工館路線或配送車。請回到首頁。")},run.AbortBoss);
            return;
        }
        circuit = new DeliveryBossRoute(engineering.transform);
        savedMeals = PlayerStats.Deliveries;
        savedTreasures = TreasureInventory.CaptureForRetry();
        StartBossRace();
    }

    internal void PlayBossMusic(int stage = 0)
    {
        if (bossTracks == null)
        {
            bossTracks = new AudioClip[3];
            for (int i = 0;i<bossTracks.Length;i++) bossTracks[i] = Resources.Load<AudioClip>("BossAudio/Delivery"+(i+1));
            warningSound = Resources.Load<AudioClip>("BossAudio/Warning");
            skidSound = Resources.Load<AudioClip>("BossAudio/Skid");
            bossMusic = gameObject.AddComponent<AudioSource>();
            bossMusic.playOnAwake = false;
            bossMusic.loop = true;
            raceSounds = gameObject.AddComponent<AudioSource>();
            raceSounds.playOnAwake = false;
        }
        if (!bossTracks[stage]) return;
        bossMusic.volume = .34f;
        if (bossMusic.clip == bossTracks[stage] && bossMusic.isPlaying) return;
        bossMusic.clip = bossTracks[stage];
        bossMusic.Play();
    }

    void StartBossRace()
    {
        CloseActor();
        ClearRaceObjects();
        TreasureInventory.RestoreForRetry(savedTreasures);
        PlayerStats.AddDeliveries(savedMeals-PlayerStats.Deliveries);
        chapter = 1;
        raceTime = RaceSeconds;
        raceElapsed = progress = attackAt = shortcutAge = 0;
        bossFines = 0;
        nextAttack = 4f;
        carProgress = 12;
        carSpeed = 0;
        brakingFinished = shortcutUsed = wasTouching = attackRight = false;
        Vector3 start = circuit.At(0,out var heading);
        PutBike(start + Vector3.up*.045f,Quaternion.LookRotation(heading));
        var prefab = Resources.Load<GateEntranceCast>("GateEntranceCast");
        bossCast = SpawnRaceCar(prefab,"資工某的配送車");
        var car = bossCast.car;
        car.transform.SetPositionAndRotation(circuit.At(carProgress,out heading),Quaternion.LookRotation(heading));
        car.ResetMotion(0);
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader) shader = Shader.Find("Sprites/Default");
        raceMaterial = new Material(shader);
        AddBossBox(car.transform);
        checkpoint = RoadLine("配送檢查點",DeliveryStoryView.Gold,.13f);
        danger = RoadLine("配送車預告區",new Color(1,.2f,.09f),.085f);
        danger.enabled = false;
        BuildBossUI();
        PlayBossMusic();
        run.StartBossDriving(raceTime);
        view.Subtitle(BossSpeaker+"：路線已規劃完成。玩家預估勝率：0%",3.7f);
    }

    GateEntranceCast SpawnRaceCar(GateEntranceCast prefab,string title)
    {
        var cast = Instantiate(prefab);
        cast.name = title;
        cast.left.gameObject.SetActive(false);
        cast.right.gameObject.SetActive(false);
        return cast;
    }

    void AddBossBox(Transform car)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "配送車後置保溫箱";
        box.transform.SetParent(car,false);
        box.transform.localPosition = new Vector3(0,1.11f,-1.34f);
        box.transform.localScale = new Vector3(1.32f,.66f,.92f);
        box.GetComponent<Collider>().enabled = false;
        var props = new MaterialPropertyBlock();
        props.SetColor("_BaseColor",new Color(.87f,.25f,.12f));
        var mesh = box.GetComponent<MeshRenderer>();
        mesh.sharedMaterial = raceMaterial;
        mesh.SetPropertyBlock(props);
    }

    LineRenderer RoadLine(string label,Color color,float width)
    {
        var line = new GameObject(label).AddComponent<LineRenderer>();
        line.sharedMaterial = raceMaterial;
        var props = new MaterialPropertyBlock();
        props.SetColor("_BaseColor",color);
        line.SetPropertyBlock(props);
        line.startColor = line.endColor = color;
        line.widthMultiplier = width;
        line.loop = true;
        line.positionCount = 4;
        return line;
    }

    void BuildBossUI()
    {
        bossUi = view.Block(view.Root,"最終配送儀表",new(.5f,1),new(0,-258),new(545,87),Ink).rectTransform;
        bossName = view.Label(bossUi,"信心值",Center,new(0,23),new(500,43),27,Gold);
        bossName.alignment = TextAlignmentOptions.Center;
        view.Block(bossUi,"信心底線",Center,new(0,-26),new(464,13),new Color(.27f,.30f,.23f));
        confidence = view.Block(bossUi,"信心進度",Center,new(0,-26),new(464,13),Gold);
        confidence.rectTransform.pivot = new Vector2(0,.5f);
        confidence.rectTransform.anchoredPosition = new Vector2(-232,-26);
        bossTask = view.Label(view.Root,"下一步",new(.5f,0),new(0,112),new(980,62),28,Paper);
        bossTask.alignment = TextAlignmentOptions.Center;
        bossTask.outlineWidth = .25f;
        bossCue = view.Label(view.Root,"賽車預告",new(.5f,1),new(0,-326),new(580,42),27,Gold);
        bossCue.alignment = TextAlignmentOptions.Center;
        SetConfidence(100);
        guideFormat = currentCue = null;
    }

    void SetConfidence(int value)
    {
        if (!bossName) return;
        bossName.SetText("資工某　系統信心值 {0:0}%",value);
        confidence.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,464*value/100f);
    }

    float Target => chapter == 1 ? circuit.First : chapter == 2 ? circuit.Second : brakingFinished ? circuit.Finish : circuit.Crossing;

    internal void TickBoss(float dt)
    {
        if (PauseMenu.IsPaused || dt <= 0) return;
        raceTime -= dt;
        run.SetBossTime(raceTime);
        if (raceTime <= 0 || PlayerStats.Deliveries <= 0)
        {
            LoseBoss(raceTime <= 0 ? "配送超時。" : "餐點全部損失。");
            return;
        }
        raceElapsed += dt;
        float near = circuit.Project(transform.position,Mathf.Max(0,progress-14),Mathf.Min(Target+5,progress+14),out float error);
        if (error < 3.5f*3.5f) progress = Mathf.Max(progress,near);
        TrafficAttack(dt);
        if (!run.Running) return;
        Vector3 target = circuit.At(Target,out _);
        Vector3 difference = transform.position-target;
        difference.y = 0;
        bool atCheckpoint = difference.sqrMagnitude <= 3.4f*3.4f && progress >= Target-4f;
        float ahead = Mathf.Min(Target, progress+17);
        Vector3 guide = circuit.At(ahead,out Vector3 direction);
        PlaceRoadRectangle(checkpoint,guide,direction,2f,ahead >= Target-1 ? 2.45f : .75f);
        string arrow = SteeringCue(circuit.At(Mathf.Min(Target,progress+9),out _));
        if (chapter < 3)
        {
            bool turn = Mathf.Abs(progress - (chapter == 1 ? circuit.NorthTurn : circuit.SouthTurn)) < 16;
            Guide(turn ? "缺口迴轉 · 放慢車速" : "下一個配送點",arrow);
        }
        else if (brakingFinished && atCheckpoint)
            Guide("煞停，按 E / A 交付餐點","");
        else
            Guide(brakingFinished ? "交付點" : "注意前方行人",arrow);

        if (!atCheckpoint) return;
        if (chapter == 1) { NextBossChapter(); return; }
        if (chapter == 2) { NextBossChapter(); return; }
        if (!brakingFinished) { BeginFinalBrake(); return; }
        if (Interact && Mathf.Abs(GetComponent<MotorcycleController>().SpeedKmh) <= 5f) CompleteBossRace();
    }

    void Guide(string instruction,string arrow)
    {
        int metres = Mathf.CeilToInt(Mathf.Max(0,Target-progress));
        if (guideFormat == instruction && guideArrow == arrow && guideDistance == metres) return;
        guideFormat = instruction;
        guideArrow = arrow;
        guideDistance = metres;
        bossTask.text = arrow.Length == 0 ? instruction : $"{arrow}　{instruction}　{metres} m";
    }

    void Cue(string text)
    {
        if (currentCue == text) return;
        currentCue = text;
        bossCue.text = text;
    }

    string SteeringCue(Vector3 aim)
    {
        var delta = transform.InverseTransformPoint(aim);
        if (delta.z < -1.5f) return "後方";
        if (delta.x > 2.4f) return "右側";
        if (delta.x < -2.4f) return "左側";
        return "前方";
    }

    void NextBossChapter()
    {
        chapter++;
        nextAttack = raceElapsed+3f;
        attackAt = 0;
        if (chapter == 2)
        {
            SetConfidence(70);
            view.Subtitle($"系統：實際配送表現高於預估\n{BossSpeaker}：小誤差",3.4f);
            PlayBossMusic(1);
        }
        else
        {
            SetConfidence(35);
            view.Subtitle(BossSpeaker+"：只要最後比你快，前面的誤差都不重要！",3.6f);
            PlayBossMusic(2);
            StartSmoke();
        }
    }

    void StartSmoke()
    {
        if (smoke) return;
        var obj = new GameObject("配送車故障煙霧");
        obj.transform.SetParent(bossCast.car.transform,false);
        obj.transform.localPosition = new Vector3(0,1.05f,.9f);
        smoke = obj.AddComponent<ParticleSystem>();
        var main = smoke.main;
        main.startSpeed = .95f;
        main.startColor = new Color(.31f,.32f,.29f,.65f);
        main.startLifetime = 1.2f;
        main.startSize = .43f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 35;
        var emission = smoke.emission;
        emission.rateOverTime = 17f;
        obj.transform.localRotation = Quaternion.Euler(-80,0,0);
        smoke.Play();
    }

    void TrafficAttack(float dt)
    {
        var car = bossCast.car;
        float phaseEnd = chapter == 1 ? circuit.First+4 : chapter == 2 ? circuit.Second+4 :
            (brakingFinished ? circuit.Finish-7 : circuit.Crossing-3);
        bool turning = Mathf.Abs(carProgress-circuit.NorthTurn)<11 || Mathf.Abs(carProgress-circuit.SouthTurn)<11;
        if (!shortcutUsed && chapter == 2 && carProgress >= circuit.Shortcut && progress > circuit.Shortcut-34)
        {
            shortcutUsed = true;
            shortcutAge = .001f;
            attackAt = 0;
            nextAttack = raceElapsed+7;
            view.Subtitle(BossSpeaker+"：正在重新計算……這次不可能再慢!",2f);
            opposingCast = SpawnRaceCar(Resources.Load<GateEntranceCast>("GateEntranceCast"),"對向來車");
        }
        float offset = 0;
        float speed = Mathf.Clamp(10.5f + (progress+15-carProgress)*.23f,4.5f,16.5f);
        if (turning) speed = Mathf.Min(speed,4);
        if (shortcutAge > 0 && shortcutAge < 5.3f)
        {
            float previous = shortcutAge;
            shortcutAge += dt;
            Cue("配送車準備逆向抄近路");
            danger.enabled = false;
            // First show the intention, then nose left and stop for the oncoming car near the junction.
            offset = -3.6f * Mathf.Sin(Mathf.PI*Mathf.Clamp01((shortcutAge-AttackLead)/3.6f));
            speed = shortcutAge < AttackLead ? 2 : 0;
            if (previous < 2.4f && shortcutAge >= 2.4f)
                view.Subtitle($"系統：最佳路線遭遇未建模障礙。\n主角：那叫對向來車　　{BossSpeaker}：……",3.2f);
            if (opposingCast)
            {
                Vector3 basePoint = circuit.At(circuit.Shortcut-14+shortcutAge*7.5f,out var opposingHeading);
                opposingHeading = -opposingHeading;
                var side = Vector3.Cross(Vector3.up,opposingHeading);
                var van = opposingCast.car;
                van.transform.SetPositionAndRotation(basePoint+side*4.85f,Quaternion.LookRotation(opposingHeading));
                van.Drive(dt*7.5f,dt);
                if (shortcutAge >= 5.3f) { Destroy(opposingCast.gameObject); opposingCast = null; }
            }
        }
        else
        {
            if (!turning && raceElapsed >= nextAttack && carProgress < phaseEnd-8 && Mathf.Abs(carProgress-progress) < 28)
            {
                attackRight = !attackRight;
                attackAt = raceElapsed;
                nextAttack = raceElapsed + (chapter == 1 ? 8.5f : 6.7f);
                if (warningSound) raceSounds.PlayOneShot(warningSound,.55f);
            }
            float age = attackAt > 0 ? raceElapsed-attackAt : 100f;
            bool telegraph = age < AttackLead && !turning;
            bool dashing = age >= AttackLead && age < AttackLead+2f && !turning;
            bool surge = chapter > 1 && !attackRight;
            Cue(telegraph ? (surge ? "配送車蓄力衝刺！" : "注意方向燈，配送車即將切入！") : "");
            offset = dashing ? (attackRight ? 1.15f : -1.15f)*Mathf.Sin((age-AttackLead)*Mathf.PI/2) : 0;
            if (dashing) speed = Mathf.Min(19,speed+(surge ? 4.8f : 1.2f));
            car.SetLights(turning || carSpeed > speed,telegraph ? (attackRight ? 1 : -1) : 0,Mathf.Repeat(age,.40f)<.22f);
            danger.enabled = telegraph;
            if (telegraph)
            {
                Vector3 warning = circuit.At(Mathf.Min(phaseEnd,carProgress+10),out var tangent);
                PlaceRoadRectangle(danger,warning+Vector3.Cross(Vector3.up,tangent)*(attackRight ? 1f : -1f),tangent,.88f,4.6f);
            }
        }
        carSpeed = Mathf.MoveTowards(carSpeed,speed,dt*7.6f);
        float previousDistance = carProgress;
        carProgress = Mathf.Min(phaseEnd,carProgress+carSpeed*dt);
        Vector3 p = circuit.At(carProgress,out var heading);
        p += Vector3.Cross(Vector3.up,heading)*offset;
        car.transform.SetPositionAndRotation(p,Quaternion.LookRotation(heading));
        car.Drive(carProgress-previousDistance,dt);
        Vector3 relative = car.transform.InverseTransformPoint(transform.position);
        bool touching = Mathf.Abs(relative.x) < car.width*.5f+.27f && Mathf.Abs(relative.z)<car.length*.5f+.43f && Mathf.Abs(relative.y)<1.5f;
        if (touching && !wasTouching) run.ResolveHit(HitKind.Car,car.transform);
        wasTouching = touching;
    }

    static void PlaceRoadRectangle(LineRenderer line,Vector3 center,Vector3 direction,float width,float length)
    {
        center.y += .06f;
        Vector3 side = Vector3.Cross(Vector3.up,direction)*width;
        Vector3 front = direction*length;
        line.SetPosition(0,center+side+front);
        line.SetPosition(1,center-side+front);
        line.SetPosition(2,center-side-front);
        line.SetPosition(3,center+side-front);
    }

    void BeginFinalBrake()
    {
        SetBossHud(false);
        if (bossMusic) bossMusic.volume = .12f;
        if (skidSound) raceSounds.PlayOneShot(skidSound,.65f);
        if (bossCast) bossCast.gameObject.SetActive(false);
        danger.enabled = checkpoint.enabled = false;
        run.SetStoryPhase(DeliveryPhase.GateIntro);
        GameProgress.StopLevel();
        var gate = GetComponent<GateEntranceSequence>();
        if (!gate) gate = gameObject.AddComponent<GateEntranceSequence>();
        var point = circuit.At(circuit.Crossing+8,out Vector3 heading);
        gate.BeginFinal(run,point,heading,FinishFinalBrake);
    }

    void FinishFinalBrake(int lost)
    {
        PlayerStats.AddDeliveries(-lost);
        if (PlayerStats.Deliveries == 0) { LoseBoss("餐點全部損失。"); return; }
        brakingFinished = true;
        progress = circuit.Crossing+9;
        carProgress = circuit.Crossing-9;
        carSpeed = 0;
        PutBike(circuit.At(progress,out var heading)+Vector3.up*.045f,Quaternion.LookRotation(heading));
        bossCast.gameObject.SetActive(true);
        bossCast.car.ResetMotion(0);
        checkpoint.enabled = true;
        SetBossHud(true);
        if (bossMusic) bossMusic.volume = .39f;
        run.StartBossDriving(raceTime);
        view.Subtitle("行人已通過。把餐送到終點！",2.7f);
    }

    void SetBossHud(bool visible)
    {
        if (bossUi) bossUi.gameObject.SetActive(visible);
        if (bossTask) bossTask.gameObject.SetActive(visible);
        if (bossCue) bossCue.gameObject.SetActive(visible);
    }

    internal void RecordBossFine() => bossFines++;

    internal void LoseBoss(string reason)
    {
        GameProgress.StopLevel();
        run.SetStoryPhase(DeliveryPhase.Story);
        if (bossMusic) bossMusic.Stop();
        ClearRaceObjects();
        view.Choose(reason,"重試最終配送","回到首頁",choice =>
        {
            if (choice == 0) StartBossRace();
            else run.AbortBoss();
        });
    }

    void CompleteBossRace()
    {
        SetConfidence(0);
        GameProgress.StopLevel();
        run.SetStoryPhase(DeliveryPhase.Story);
        if (bossMusic) bossMusic.Stop();
        if (danger) danger.enabled = false;
        if (checkpoint) checkpoint.enabled = false;
        view.Say("BossResult",new Line[]
        {
            new("配送完成","安全配送測試：通過。\n餐點送達。\n模型預測錯誤。\n交通違規："+bossFines)
        }, () => { ClearRaceObjects(); PresentEnding(); });
    }

    void ClearRaceObjects()
    {
        SetBossHud(false);
        if (bossUi) Destroy(bossUi.gameObject);
        if (bossTask) Destroy(bossTask.gameObject);
        if (bossCue) Destroy(bossCue.gameObject);
        if (bossCast) { bossCast.gameObject.SetActive(false); Destroy(bossCast.gameObject); }
        if (opposingCast) Destroy(opposingCast.gameObject);
        if (checkpoint) Destroy(checkpoint.gameObject);
        if (danger) Destroy(danger.gameObject);
        if (raceMaterial) Destroy(raceMaterial);
        bossCast = opposingCast = null;
        smoke = null;
    }

    void ClearBoss()
    {
        ClearRaceObjects();
        if (bossMusic) bossMusic.Stop();
        circuit = null;
    }

    partial void PresentEnding();
}
