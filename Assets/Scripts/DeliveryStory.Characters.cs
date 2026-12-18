using UnityEngine;
using UnityEngine.UI;
using static DeliveryStoryView;

public sealed partial class DeliveryStory
{
    GateEntranceCast dialogueCast;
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
        OpenGraduate();
        if (!actor) { GraduateDialogue(); return; }
        graduateApproaching = true;
        arrivalTime = 0;
        fade = view.Block(view.Root,"轉角淡入",Center,Vector2.zero,Vector2.zero,Color.black);
        fade.rectTransform.anchorMin = Vector2.zero;
        fade.rectTransform.anchorMax = Vector2.one;
        fade.raycastTarget = true;
    }

    void OpenGraduate()
    {
        var prefab = Resources.Load<GateEntranceCast>("GateEntranceCast");
        if (!prefab) return;
        dialogueCast = Instantiate(prefab);
        dialogueCast.name = "食評研究生劇情演員";
        dialogueCast.car.gameObject.SetActive(false);
        dialogueCast.right.gameObject.SetActive(false);
        actor = dialogueCast.left;
        // Frame the right-turn corner where the rider just arrived.
        viewForward = DeliveryRoute.Eastbound;
        viewFrom = Ground(DeliveryRoute.GraduateStop);
        Vector3 right = Vector3.Cross(Vector3.up,viewForward);
        walkTo = Ground(viewFrom + viewForward * 5.8f + right * 1.2f);
        walkFrom = Ground(DeliveryRoute.GraduateStop + viewForward * 4 + right * 8.5f);
        actor.transform.SetPositionAndRotation(walkFrom,Quaternion.LookRotation(-viewForward));
        OpenStoryCamera();
        FrameActor(walkFrom);
    }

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
        null, EndGraduate);   // 跳過 also bypasses the choice and goes straight into stage 3's countdown
    }

    void AnswerGraduate(int answer)
    {
        view.Say("GraduateReply"+answer,new Line[]
        {
            new("美食研究所碩士學生",answer == 0 ? "我只是提供學術上的意見" : "我還有論文要寫"),
            new("配送目標","把餐送到資工館正門")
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
        actor = null;
        savedCamera = null;
        savedMap = null;
        dialogueCamera = null;
        dialogueCast = null;
    }
}
