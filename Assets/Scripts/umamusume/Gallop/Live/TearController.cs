using Gallop;
using UnityEngine;

public class TearController
{
    public GameObject TearObject_0;
    public GameObject TearObject_1;

    public Material CurrentMaterial;
    public Material TearMaterial_0;
    public Material TearMaterial_1;

    public int CurrenObject;
    public int CurrentDir;
    public float Weight;
    public float Speed = 1;

    private Animator CurrentAnimator;
    private Animator Animator_0;
    private Animator Animator_1;

    private Transform AttachBone_2_L;
    private Transform AttachBone_2_R;
    private Transform AttachBone_3_L;
    private Transform AttachBone_3_R;

    private AssetHolder CurrentAssetHolder;
    private AssetHolder AssetHolder0;
    private AssetHolder AssetHolder1;

    bool intialized;
    public TearController(int id ,Transform headBone, GameObject tearPrefab_0, GameObject tearPrefab_1, int dir, int currentObject)
    {
        AttachBone_2_L = headBone.transform.Find("Eye_tear_attach_02_L");
        AttachBone_2_R = headBone.transform.Find("Eye_tear_attach_02_R");
        AttachBone_3_L = headBone.transform.Find("Eye_tear_attach_03_L");
        AttachBone_3_R = headBone.transform.Find("Eye_tear_attach_03_R");

        chin = headBone.Find("Chin");
        if (chin) defaultChin = chin.localPosition;
        if (AttachBone_3_L) defaultLeft = AttachBone_3_L.localPosition;
        if (AttachBone_3_R) defaultRight = AttachBone_3_R.localPosition;

        TearObject_0 = tearPrefab_0;
        AssetHolder0 = TearObject_0.GetComponent<AssetHolder>();
        TearMaterial_0 = TearObject_0.GetComponentInChildren<SkinnedMeshRenderer>().material;
        TearMaterial_0.SetFloat("_OffsetFactor", -1000);
        TearMaterial_0.SetFloat("_StencilMask", id);
        TearMaterial_0.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.Equal);
        TearMaterial_0.SetFloat("_StencilOp", (float)UnityEngine.Rendering.StencilOp.Keep);
        TearMaterial_0.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        Animator_0 = TearObject_0.GetComponent<Animator>();
        var clip = AssetHolder0._assetTable["default_animation"] as AnimationClip;
        var controller = new AnimatorOverrideController(Animator_0.runtimeAnimatorController);
        controller["anm_tear000_00"] = clip;
        Animator_0.runtimeAnimatorController = controller;

        TearObject_1 = tearPrefab_1;
        AssetHolder1 = TearObject_1.GetComponent<AssetHolder>();
        TearMaterial_1 = TearObject_1.GetComponentInChildren<SkinnedMeshRenderer>().material;
        TearMaterial_1.SetFloat("_OffsetFactor", -1000);
        TearMaterial_1.SetFloat("_StencilMask", id);
        TearMaterial_1.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.Equal);
        TearMaterial_1.SetFloat("_StencilOp", (float)UnityEngine.Rendering.StencilOp.Keep);
        TearMaterial_1.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        Animator_1 = TearObject_1.GetComponent<Animator>();
        clip = AssetHolder1._assetTable["default_animation"] as AnimationClip;
        controller = new AnimatorOverrideController(Animator_1.runtimeAnimatorController);
        controller["anm_tear000_00"] = clip;
        Animator_1.runtimeAnimatorController = controller;

        SetWegiht(0);
        SetDir(dir);
        SetObject(currentObject);

        intialized = true;
    }

    public void SetDir(int dir)
    {
        if (intialized && ((dir > 0 && CurrentDir > 0) || (dir <= 0 && CurrentDir <= 0))) return;

        CurrentDir = dir;
        if (dir > 0)//RightEye
        {
            TearObject_0.transform.position = AttachBone_3_R.position;
            TearObject_1.transform.position = AttachBone_2_R.position;
            TearObject_0.transform.localScale = new Vector3(-1, 1, 1);
            TearObject_1.transform.localScale = new Vector3(-1, 1, 1);
        }
        else//LeftEye
        {
            TearObject_0.transform.position = AttachBone_3_L.position;
            TearObject_1.transform.position = AttachBone_2_L.position;
            TearObject_0.transform.localScale = new Vector3(1, 1, 1);
            TearObject_1.transform.localScale = new Vector3(1, 1, 1);
        }
    }

    public void SetObject(int curObject)
    {
        if (intialized && ((curObject < 1 && CurrenObject < 1) || (curObject >= 1 && CurrenObject >= 1))) return;

        CurrenObject = curObject;
        CurrentAnimator = (curObject < 1) ? Animator_0 : Animator_1;
        CurrentMaterial = (curObject < 1) ? TearMaterial_0 : TearMaterial_1;
        CurrentAssetHolder = (curObject < 1) ? AssetHolder0 : AssetHolder1;
        if (Weight > 0)
        {
            TearObject_0.SetActive(curObject < 1);
            TearObject_1.SetActive(curObject >= 1);
        }
    }

    public void SetWegiht(float weight)
    {
        if (intialized && (weight <= 0 && Weight <= 0)) return;

        Weight = weight;
        if (weight <= 0)
        {
            TearObject_0.SetActive(false);
            TearObject_1.SetActive(false);
        }
        else
        {
            TearObject_0.SetActive(CurrenObject < 1);
            TearObject_1.SetActive(CurrenObject >= 1);
        }
    }

    public void SetSpeed(float speed)
    {
        if (speed == Speed) return;
        Speed = speed;
        Animator_0.speed = speed;
        Animator_1.speed = speed;
    }

    // Story has its own pausable clock. A slot remains independent of the
    // driven-key locator until its fade-out finishes.
    internal bool StoryDriven => storyClip;
    private AnimationClip storyClip;
    private readonly Transform chin;
    private readonly Vector3 defaultChin, defaultLeft, defaultRight;
    private Transform inner, middle, outer, joint0, joint1, joint2;
    private bool storyVisible, waitForBlink, loop, followJoints;
    private float minTime, maxTime;
    private float storyTime, storyAlpha, storyFade;
    private const float FadeSeconds = .2f;

    internal void SetStoryDrop(int resource, int side, bool show, float alpha, float speed)
    {
        if (!show)
        {
            if (!storyClip) return;
            if (waitForBlink) ResetStoryDrop();
            else storyVisible = false;
            return;
        }
        if (!storyClip)
        {
            SetObject(resource);
            SetDir(side);
            storyClip = CurrentAssetHolder.Get<AnimationClip>("default_animation");
            loop = CurrentAssetHolder.GetValue("loop") > 0f;
            followJoints = CurrentAssetHolder.GetValue("attach_type") == 1;
            minTime = CurrentAssetHolder.GetValue("normalize_min_time");
            maxTime = CurrentAssetHolder.GetValue("normalize_max_time");
            middle = side == 0 ? AttachBone_2_L : AttachBone_2_R;
            outer = side == 0 ? AttachBone_3_L : AttachBone_3_R;
            if (followJoints)
            {
                inner = middle.parent.Find(side == 0 ? "Eye_tear_attach_01_L" : "Eye_tear_attach_01_R");
                joint0 = CurrentAnimator.transform.Find("joint000");
                joint1 = joint0.Find("joint001");
                joint2 = joint0.Find("joint002");
            }
            CurrentAnimator.enabled = false;
            waitForBlink = true;
        }
        storyVisible = true;
        storyAlpha = alpha;
        SetSpeed(speed);
    }

    internal void SampleStoryDrop(float delta, bool blinking)
    {
        if (!storyClip || (waitForBlink && blinking)) return;
        waitForBlink = false;
        storyFade = Mathf.MoveTowards(storyFade, storyVisible ? 1f : 0f, delta / FadeSeconds);
        if (!storyVisible && storyFade <= 0f)
        {
            ResetStoryDrop();
            return;
        }
        // Both animation clips are imported as looping. The prefab decides
        // whether this particular effect ends after one cycle.
        storyTime += delta * Speed;
        if (storyTime >= storyClip.length)
        {
            if (!loop)
            {
                ResetStoryDrop();
                return;
            }
            storyTime = Mathf.Repeat(storyTime, storyClip.length);
        }
        SetWegiht(storyFade * storyAlpha);
        if (Weight <= 0f) return;
        storyClip.SampleAnimation(CurrentAnimator.gameObject, storyTime);
        float normalized = storyTime / storyClip.length;
        if (followJoints)
        {
            // Attach01 follows the animated eyelid, including blinks.
            Follow(joint0, middle);
            Follow(joint1, inner);
            Follow(joint2, outer);
        }
        else if (!blinking && chin)
        {
            FollowCheek(Mathf.InverseLerp(minTime, maxTime, normalized));
        }
        ApplyOffset(normalized);
    }

    private static void Follow(Transform joint, Transform source)
    {
        joint.position = source.position;
        joint.localScale = source.localScale;
    }

    // Attach00 blends away the eyelid displacement as the drop reaches the chin.
    private void FollowCheek(float progress)
    {
        bool right = CurrentDir > 0;
        var origin = right ? defaultRight : defaultLeft;
        var offset = chin.localPosition - defaultChin;
        offset.x = 0f;
        var start = outer.localPosition;
        var span = start - chin.localPosition;
        var rest = origin - defaultChin;
        var scale = new Vector3(
            Mathf.Abs(start.x) / Mathf.Max(Mathf.Abs(origin.x), 1e-6f),
            Mathf.Abs(span.y) / Mathf.Max(Mathf.Abs(rest.y), 1e-6f),
            (Mathf.Abs(span.z) + .1f) / (Mathf.Abs(rest.z) + .1f));
        var root = CurrentAnimator.transform;
        root.localPosition = Vector3.Lerp(start, origin + offset, progress);
        scale = Vector3.Lerp(scale, Vector3.one, progress);
        if (right) scale.x = -scale.x;
        root.localScale = scale;
    }

    internal void ResetStoryDrop()
    {
        if (!storyClip) return;
        SetWegiht(0f);
        CurrentAnimator.enabled = true;
        storyClip = null;
        storyTime = storyFade = 0f;
        SetSpeed(1f);
    }

    public void UpdateOffset()
    {
        if (Weight <= 0 || StoryDriven) return;
        ApplyOffset(Mathf.Repeat(CurrentAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1));
    }

    private void ApplyOffset(float time)
    {
        var width = (int)CurrentAssetHolder._assetTableValue["texture_width"];
        var height = (int)CurrentAssetHolder._assetTableValue["texture_height"];
        var partWidth = (int)CurrentAssetHolder._assetTableValue["texture_part_width"];
        var partHeight = (int)CurrentAssetHolder._assetTableValue["texture_part_height"];
        var offset = GetTextureOffset(time, width, height, partWidth, partHeight);
        CurrentMaterial.SetColor("_TexScrollParam", new Color(offset.x, -offset.y, 0, Weight));
    }

    private Vector2 GetTextureOffset(float time,int w,int h,int pw ,int ph)
    {
        int wCount = w / pw;
        int hCount = h / ph;
        int index = (int)(time * (wCount * hCount));
        return new Vector2((index % wCount) / (float)wCount,(index/wCount)/(float)hCount); 
    }

    
} 

