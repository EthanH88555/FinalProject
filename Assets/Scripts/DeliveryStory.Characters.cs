using UnityEngine;
using UnityEngine.UI;
using static DeliveryStoryView;

public sealed partial class DeliveryStory
{
    GateEntranceCast dialogueCast;
    TrafficSystem hiddenTraffic;
    Pedestrian actor;
    Camera dialogueCamera, savedCamera;
    Canvas savedMap;
    bool mapVisible;
    Image fade;
    Vector3 walkFrom, walkTo;
    Vector3 viewFrom, viewForward;   // where the scene is watched from (the graduate's corner)
    float arrivalTime;
    bool graduateApproaching;

    public void BeginGraduate()
    {
        view.Subtitle("",0);
        OpenActor();
        if (!actor) { GraduateDialogue(); return; }
        graduateApproaching = true;
        arrivalTime = 0;
        fade = view.Block(view.Root,"轉角淡入",Center,Vector2.zero,Vector2.zero,Color.black);
        fade.rectTransform.anchorMin = Vector2.zero;
        fade.rectTransform.anchorMax = Vector2.one;
        fade.raycastTarget = true;
    }

    void OpenActor()
    {
        dialogueCast = CreateStoryCast();
        if (!dialogueCast) return;
        actor = dialogueCast.left;
        // The graduate is met at the original right-turn corner, looking east, while the bike waits at the 活動中心.
        Vector3 direction = DeliveryRoute.Eastbound;
        Vector3 right = Vector3.Cross(Vector3.up,direction);
        Vector3 origin = Ground(DeliveryRoute.GraduateScene);
        viewFrom = origin;
        viewForward = direction;
        // Keep the graduate on the flat south sidewalk between the roadside trees (f 3.1 and 11.4), avoiding the
        // 20 cm kerb drop and parked/frozen traffic in the bike lane.
        walkTo = Ground(origin + direction * 5.8f + right * 2.75f);
        walkFrom = Ground(origin + direction * 8.4f + right * 5.1f);
        actor.transform.SetPositionAndRotation(walkFrom,Quaternion.LookRotation(walkTo - walkFrom));
        hiddenTraffic = TrafficSystem.Instance;
        if (hiddenTraffic) hiddenTraffic.HideForCutscene();
        OpenStoryCamera();
        FrameActor(walkFrom);
    }

    // The story camera replaces the rider's view and hides the minimap; CloseActor restores both. The frog ending
    // (DeliveryStory.Ending) opens it too.
    void OpenStoryCamera()
    {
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
    }

    GateEntranceCast CreateStoryCast()
    {
        var prefab = Resources.Load<GateEntranceCast>("GateEntranceCast");
        if (!prefab) return null;
        var cast = Instantiate(prefab);
        cast.name = "食評研究生劇情演員";
        cast.car.gameObject.SetActive(false);
        cast.right.gameObject.SetActive(false);
        return cast;
    }

    void FrameActor(Vector3 at)
    {
        if (!dialogueCamera) return;
        var pos = viewFrom + Vector3.up*1.6f + viewForward * 2f;
        dialogueCamera.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(at + Vector3.up*1.08f-pos));
    }

    void UpdateGraduate()
    {
        if (!graduateApproaching) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime,.06f);
        arrivalTime += dt;
        float u = Mathf.Clamp01((arrivalTime-.24f)/2.2f);
        Vector3 p = Ground(Vector3.Lerp(walkFrom,walkTo,Mathf.SmoothStep(0,1,u)));
        Vector3 facing = u < .9f ? walkTo - walkFrom : viewFrom - walkTo;
        facing.y = 0;
        actor.transform.SetPositionAndRotation(p,Quaternion.LookRotation(facing.sqrMagnitude > .001f ? facing : -viewForward));
        actor.Animate(u < 1 ? 1.6f : 0,dt);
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
        null, EndGraduate);   // 跳過 beside 下一句 skips the choice and goes straight into stage 3's countdown
    }

    void AnswerGraduate(int answer)
    {
        view.Say("GraduateReply"+answer,new Line[]
        {
            new("美食研究所碩士學生",answer == 0 ? "我只是提供學術上的意見" : "我還有論文要寫"),
            new("配送目標","把餐送到資工館側門")
        }, EndGraduate, StartActionLabel);
    }

    void EndGraduate()
    {
        CloseActor();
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
        if (hiddenTraffic) hiddenTraffic.ShowAfterCutscene(transform.position, 30f);
        hiddenTraffic = null;
        actor = null;
        savedCamera = null;
        savedMap = null;
        dialogueCamera = null;
        dialogueCast = null;
    }
}
