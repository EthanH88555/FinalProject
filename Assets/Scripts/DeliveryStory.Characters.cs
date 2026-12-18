using UnityEngine;
using UnityEngine.UI;
using static DeliveryStoryView;

public sealed partial class DeliveryStory
{
    const string BossSpeaker = "資工某a.k.a.A咖新老闆";
    GateEntranceCast dialogueCast;
    GateEntranceCast waitingCustomer;
    Pedestrian actor;
    Camera dialogueCamera, savedCamera;
    Canvas savedMap;
    bool mapVisible;
    Image fade;
    Vector3 walkFrom, walkTo;
    Vector3 viewFrom, viewForward;   // where the scene is watched from (the rider, or the graduate's corner)
    float arrivalTime;
    bool graduateApproaching;

    public void BeginGraduate()
    {
        view.Subtitle("",0);
        OpenActor(false);
        if (!actor) { GraduateDialogue(); return; }
        graduateApproaching = true;
        arrivalTime = 0;
        fade = view.Block(view.Root,"轉角淡入",Center,Vector2.zero,Vector2.zero,Color.black);
        fade.rectTransform.anchorMin = Vector2.zero;
        fade.rectTransform.anchorMax = Vector2.one;
        fade.raycastTarget = true;
    }

    void OpenActor(bool boss, bool atEntrance = false)
    {
        if (atEntrance)
        {
            PlaceWaitingCustomer();
            dialogueCast = waitingCustomer;
            waitingCustomer = null;
        }
        else dialogueCast = CreateStoryCast(boss);
        if (!dialogueCast) return;
        actor = boss ? dialogueCast.right : dialogueCast.left;
        Vector3 direction = transform.forward;
        Vector3 right = transform.right;
        Vector3 origin = transform.position;
        if (!boss && !atEntrance)
        {
            // The graduate is met at the original right-turn corner, looking east, while the bike waits at the 活動中心.
            direction = DeliveryRoute.Eastbound;
            right = Vector3.Cross(Vector3.up,direction);
            origin = Ground(DeliveryRoute.GraduateScene);
        }
        viewFrom = origin;
        viewForward = direction;
        if (atEntrance)
        {
            walkFrom = walkTo = actor.transform.position;
            actor.transform.rotation = FaceFlat(transform.position-walkTo);
        }
        else
        {
            walkTo = Ground(origin + direction * 5.8f + right * 1.2f);
            // The student crosses from the right side of the east road, as in the first design.
            walkFrom = Ground(boss ? walkTo : DeliveryRoute.GraduateScene + direction * 4 + right * 8.5f);
            actor.transform.SetPositionAndRotation(walkFrom,Quaternion.LookRotation(-direction));
        }
        savedCamera = GetComponentInChildren<Camera>();
        dialogueCamera = new GameObject("劇情鏡頭").AddComponent<Camera>();
        if (savedCamera)
        {
            dialogueCamera.CopyFrom(savedCamera);
            savedCamera.enabled = false;
        }
        dialogueCamera.fieldOfView = 52;
        var minimap = FindAnyObjectByType<Minimap>();
        if (minimap && (savedMap = minimap.GetComponentInParent<Canvas>()))
        {
            mapVisible = savedMap.enabled;
            savedMap.enabled = false;
        }
        if (atEntrance) FrameCustomerAtDoor();
        else FrameActor(boss ? walkTo : walkFrom);
    }

    GateEntranceCast CreateStoryCast(bool boss)
    {
        var prefab = Resources.Load<GateEntranceCast>("GateEntranceCast");
        if (!prefab) return null;
        var cast = Instantiate(prefab);
        cast.name = boss ? "資工某劇情演員" : "食評研究生劇情演員";
        cast.car.gameObject.SetActive(false);
        (boss ? cast.left : cast.right).gameObject.SetActive(false);
        return cast;
    }

    void PlaceWaitingCustomer()
    {
        if (waitingCustomer) return;
        waitingCustomer = CreateStoryCast(true);
        if (!waitingCustomer) return;
        waitingCustomer.right.transform.SetPositionAndRotation(Ground(DeliveryRoute.CsieEntrance),
            FaceFlat(DeliveryRoute.CsieOutward));
    }

    void RemoveWaitingCustomer()
    {
        if (waitingCustomer) Destroy(waitingCustomer.gameObject);
        waitingCustomer = null;
    }

    static Quaternion FaceFlat(Vector3 direction)
    {
        direction.y = 0;
        return Quaternion.LookRotation(direction.sqrMagnitude > .001f ? direction : Vector3.forward);
    }

    void FrameActor(Vector3 at)
    {
        if (!dialogueCamera) return;
        var pos = viewFrom + Vector3.up*1.6f + viewForward * 2f;
        dialogueCamera.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(at + Vector3.up*1.08f-pos));
    }

    void FrameCustomerAtDoor()
    {
        if (!dialogueCamera) return;
        Vector3 outward = DeliveryRoute.CsieOutward;
        Vector3 side = Vector3.Cross(outward,Vector3.up);
        Vector3 target = walkTo + Vector3.up*1.1f;
        Vector3 eye = Ground(walkTo+outward*5.4f)+Vector3.up*1.72f;
        for (int i = 0; i < 3; i++)
        {
            Vector3 candidate = eye + side*(i == 1 ? -1.5f : i == 2 ? 1.5f : 0);
            if (Physics.Linecast(candidate,target,~0,QueryTriggerInteraction.Ignore)) continue;
            eye = candidate;
            break;
        }
        dialogueCamera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
    }

    void UpdateGraduate()
    {
        if (!graduateApproaching) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime,.06f);
        arrivalTime += dt;
        float u = Mathf.Clamp01((arrivalTime-.24f)/2.2f);
        Vector3 p = Vector3.Lerp(walkFrom,walkTo,Mathf.SmoothStep(0,1,u));
        actor.transform.SetPositionAndRotation(p,Quaternion.LookRotation(u < .9f ? walkTo-walkFrom : viewFrom-walkTo));
        actor.Animate(u < 1 ? 2.2f : 0,dt);
        FrameActor(p);
        fade.color = new Color(0,0,0,1-Mathf.Clamp01(arrivalTime/.65f));
        if (u >= 1) GraduateDialogue();
    }

    void GraduateDialogue()
    {
        graduateApproaching = false;
        if (fade) { Destroy(fade.gameObject); fade = null; }
        view.Say("Graduate",new Line[]
        {
            new("路過的學生","身為一個美食研究所碩士學生，我只說一句話吧", () => Pose(0)),
            new("美食研究所碩士學生","如果你讀過食評，你會發現 A咖的120元黃金炸豬排，<size=120%>807.1萬</size>個人說過好吃", () => Pose(-7)),
            new("美食研究所碩士學生","資料出自你手上那家店的《Google評論區》"),
            new("美食研究所碩士學生","如果你讀過食評，你也會發現，你手上那份來自暴漲又減項的 a咖 的香煎豬排，<size=120%>0個人</size>說過好吃", () => Pose(21)),
            new("主角","新老闆是誰？說出來讓大家開心一下"),
            new("美食研究所碩士學生","我怎麼知道@@", () => Pose(-3,15)),
            new("主角內心","你不知道還講得這麼完整？")
        }, () => view.Choose("你要怎麼回應？","我是外送員，你跟我講幹嘛？","所以你要不要幫我送？", AnswerGraduate),
        null, EndGraduate);   // 繼續遊戲 beside 下一句 skips the choice and goes straight into stage 3's countdown
    }

    void AnswerGraduate(int answer)
    {
        view.Say("GraduateReply"+answer,new Line[]
        {
            new("美食研究所碩士學生",answer == 0 ? "我只是提供學術上的意見" : "我還有論文要寫"),
            new("配送目標","把餐送到資工館側門")
        }, EndGraduate, ContinueGame);
    }

    void EndGraduate()
    {
        CloseActor();
        PlaceWaitingCustomer();
        run.FinishGraduateDialogue();
    }

    void Pose(float pitch, float roll = 0)
    {
        if (actor && actor.head) actor.head.localRotation = Quaternion.Euler(pitch,0,roll);
    }

    void CloseActor()
    {
        graduateApproaching = false;
        if (fade) Destroy(fade.gameObject);
        if (dialogueCamera) { dialogueCamera.enabled = false; Destroy(dialogueCamera.gameObject); }
        if (savedCamera) savedCamera.enabled = true;
        if (savedMap) savedMap.enabled = mapVisible;
        if (dialogueCast) Destroy(dialogueCast.gameObject);
        actor = null;
        savedCamera = null;
        savedMap = null;
        dialogueCamera = null;
        dialogueCast = null;
    }

    public void RevealBoss(System.Action music, System.Action start)
    {
        OpenActor(true,true);
        view.Say("BossReveal",new Line[]
        {
            new("主角","外送到了，香煎豬排套餐"),
            new("客人","比預估時間慢"),
            new("主角","我路上差點被撞，過橋又被人攔住評論豬排"),
            new("客人","我的系統計算過，這條路完全來得及"),
            new("主角","你的系統??"),
            new(BossSpeaker,"這筆訂單，是我安排的配送測試",music),
            new(BossSpeaker,"定價、品項、出餐速度、配送路線，我都算過了"),
            new("主角","你有算停紅燈、讓行人，還有取餐要等多久嗎？!"),
            new(BossSpeaker,"……那是使用者操作問題"),
            new("主角","不然你自己送一次"),
            new(BossSpeaker,"好。最後一趟，你跟我的配送系統比"),
            new(BossSpeaker,"照交通規則，把餐完整送到終點。你贏了，一百二十元黃金炸豬排恢復，並把價格調回調漲前"),
            new("主角","這次輸了，不要再說是使用者問題"),
            new(BossSpeaker,"亨，會贏喔")
        }, () =>
        {
            CloseActor();
            view.ChapterCard("BossTitle",new Line("最終配送","資工某的最佳解"),start,ContinueGame);
        }, null, () => { CloseActor(); start(); });   // 繼續遊戲 beside 下一句 skips the title card and starts the race
    }
}
