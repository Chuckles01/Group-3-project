using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

public enum ClickResult { Correct, WrongSet, WrongWay }

public enum HintLevel { Full, BitsOnly, Off }   // Full = shows the set number, BitsOnly = player works it out

[System.Serializable]
public struct CacheLine
{
    public bool valid;
    public int tag;
    public int lastUsed;   // logical clock value of the most recent access (for LRU)
}

/// <summary>
/// Owns the cache state, hands out one address at a time, and judges whether the
/// (set, way) button the player clicked is correct for a 2-way set-associative cache.
/// </summary>
public class CacheManager : MonoBehaviour
{
    [Header("Cache geometry (numSets must be a power of 2)")]
    [SerializeField] int numSets = 2;
    [SerializeField] int numWays = 2;
    [SerializeField] int offsetBits = 2;   // block size = 2^offsetBits bytes
    [SerializeField] int addressBits = 8;

    [Header("Authored level (every access is solvable)")]
    [SerializeField] List<int> accessSequence = new List<int> { 0x00, 0x04, 0x08, 0x00, 0x10, 0x0C };

    [Header("Level length")]
    [Tooltip("0 = use the Access Sequence list above. Otherwise the game generates this many crates.")]
    [SerializeField] int generatedLength = 20;
    [Tooltip("Same seed = same crates every time. Change it for a different level.")]
    [SerializeField] int levelSeed = 1;

    [Header("Scoring")]
    [SerializeField] int pointsCorrect = 100;
    [SerializeField] int pointsWrong = -50;   // negative = subtract

    [Header("Hints")]
    [SerializeField] HintLevel hintLevel = HintLevel.Full;

    [Header("UI (optional)")]
    [SerializeField] TMP_Text crateLabel;     // text on the crate, e.g. "0x08"
    [SerializeField] TMP_Text breakdownLabel; // tag | index | offset help panel
    [SerializeField] TMP_Text feedbackLabel;
    [SerializeField] TMP_Text scoreLabel;

    [Header("Events (hook up sounds / animations here)")]
    public UnityEvent<int, int> onCorrect;    // (set, way)
    public UnityEvent<int, int> onWrong;      // (set, way)
    public UnityEvent onLevelComplete;

    CacheLine[,] cache;
    readonly Dictionary<(int set, int way), CacheSlotView> slotViews = new Dictionary<(int, int), CacheSlotView>();
    int indexBits, step, clock, score, correctCount, wrongCount;
    bool awaitingClick;   // waiting for the player to pick a Way
    bool awaitingNext;    // answered correctly; waiting for the conveyor button

    int CurrentAddress => accessSequence[step];

    void Start()
    {
        indexBits = Mathf.RoundToInt(Mathf.Log(numSets, 2));
        cache = new CacheLine[numSets, numWays];
        if (generatedLength > 0) accessSequence = GenerateSequence(generatedLength);
        UpdateScore();
        ShowNextAccess();
    }

    /// <summary>
    /// Builds a longer level. Each set only ever sees (numWays + 1) different tags, so the player
    /// gets a mix of empty-Way placements, already-stored blocks, and full-set replacements.
    /// Any sequence is solvable because the rules are deterministic.
    /// </summary>
    List<int> GenerateSequence(int length)
    {
        var rng = new System.Random(levelSeed);
        var list = new List<int>();
        int tagChoices = numWays + 1;
        for (int i = 0; i < length; i++)
        {
            int set = rng.Next(numSets);
            int tag = rng.Next(tagChoices);
            int block = (tag << indexBits) | set;
            list.Add(block << offsetBits);   // offset bits left at 0
        }
        return list;
    }

    /// <summary>Each CacheSlotView registers itself here when the scene starts.</summary>
    public void RegisterSlot(CacheSlotView view) => slotViews[(view.setIndex, view.wayIndex)] = view;

    void UpdateScore() { if (scoreLabel) scoreLabel.text = $"Score: {score}"; }

    /// <summary>Called by the conveyor button. Returns true if a new address was issued
    /// (i.e. the current crate had been answered correctly), false if the press should be ignored.</summary>
    public bool NextCrate()
    {
        if (!awaitingNext)
        {
            Debug.Log($"[CacheManager] NextCrate ignored (awaitingClick={awaitingClick}, step={step}/{accessSequence.Count}).");
            return false;
        }
        awaitingNext = false;
        ShowNextAccess();
        return true;
    }

    // ---------- address math ----------
    int SetIndex(int addr) => (addr >> offsetBits) & (numSets - 1);
    int Tag(int addr)      => addr >> (offsetBits + indexBits);

    // ---------- game flow ----------
    void ShowNextAccess()
    {
        if (step >= accessSequence.Count)
        {
            awaitingClick = false;
            Say($"Level complete! Correct: {correctCount}, mistakes: {wrongCount}");
            onLevelComplete?.Invoke();
            return;
        }

        int a = CurrentAddress;
        if (crateLabel) crateLabel.text = $"0x{a:X2}";
        if (breakdownLabel) breakdownLabel.text = BuildBreakdown(a);
        awaitingClick = true;
        Say($"Crate {step + 1} of {accessSequence.Count}:  0x{a:X2}\n\nLook at the SET bits, then click the Way where it belongs.");
    }

    static string Bits(int value, int count) =>
        count <= 0 ? "-" : System.Convert.ToString(value & ((1 << count) - 1), 2).PadLeft(count, '0');

    /// <summary>Color-coded split of the address into TAG | SET | OFFSET (needs Rich Text on the TMP object).</summary>
    string BuildBreakdown(int a)
    {
        if (hintLevel == HintLevel.Off) return "";

        int tagBits = Mathf.Max(0, addressBits - offsetBits - indexBits);
        const string tagCol = "#6EC1FF", setCol = "#FFB347", offCol = "#B0B0B0";

        string text =
            $"Address 0x{a:X2}  =  {Bits(a, addressBits)}\n" +
            $"<color={tagCol}>TAG</color>      {Bits(Tag(a), tagBits)}\n" +
            $"<color={setCol}>SET</color>      {Bits(SetIndex(a), indexBits)}";

        if (hintLevel == HintLevel.Full)
            text += $"   <color={setCol}>→ Set {SetIndex(a)}</color>";

        text += $"\n<color={offCol}>OFFSET</color>   {Bits(a, offsetBits)}";
        return text;
    }

    /// <summary>Called by every Way button. This is the "did they click the right one?" check.</summary>
    public ClickResult? OnSlotClicked(int set, int way)
    {
        if (!awaitingClick) return null;   // level finished / nothing to judge

        ClickResult result = Evaluate(set, way, out string why);

        if (result == ClickResult.Correct)
        {
            // Commit to cache state
            cache[set, way] = new CacheLine { valid = true, tag = Tag(CurrentAddress), lastUsed = ++clock };
            if (slotViews.TryGetValue((set, way), out CacheSlotView slot))
                slot.Show($"0x{CurrentAddress:X2}");   // box appears (or is replaced) on the shelf
            score += pointsCorrect; correctCount++;
            Say($"<color=#5CFF7A>CORRECT!</color>  +{pointsCorrect}\n{why}" +
                (step + 1 < accessSequence.Count ? "\n\nPress the red button for the next crate." : ""));
            onCorrect?.Invoke(set, way);
            step++;
            awaitingClick = false;   // lock the Way buttons until the next crate arrives
            if (step >= accessSequence.Count) ShowNextAccess();   // that was the last one: finish now
            else awaitingNext = true;                              // otherwise wait for the conveyor button
        }
        else
        {
            // Wrong: penalise, explain, and keep the same crate so the player must retry.
            score += pointsWrong; wrongCount++;
            Say($"<color=#FF6B6B>NOT QUITE</color>  {pointsWrong}\n" +
                (result == ClickResult.WrongSet ? "Wrong set. " : "Right set, wrong way. ") + why + "\n\nTry again.");
            onWrong?.Invoke(set, way);
        }
        UpdateScore();
        return result;
    }

    // ---------- the actual rule check ----------
    ClickResult Evaluate(int clickedSet, int clickedWay, out string why)
    {
        int addr = CurrentAddress;
        int wantSet = SetIndex(addr);
        int tag = Tag(addr);

        if (clickedSet != wantSet)
        {
            why = $"The SET bits of 0x{addr:X2} are {Bits(wantSet, indexBits)}, so it belongs in Set {wantSet}.";
            return ClickResult.WrongSet;
        }

        // 1) HIT: tag already present in this set -> only that way is correct.
        for (int w = 0; w < numWays; w++)
        {
            if (cache[wantSet, w].valid && cache[wantSet, w].tag == tag)
            {
                bool ok = clickedWay == w;
                why = ok ? $"Tag {tag} was already stored in Set {wantSet}, Way {w}, so nothing is replaced."
                         : $"Tag {tag} is already stored in Way {w} of Set {wantSet}, so choose Way {w}.";
                return ok ? ClickResult.Correct : ClickResult.WrongWay;
            }
        }

        // 2) MISS with a free way -> ANY empty way is accepted.
        var empty = new List<int>();
        for (int w = 0; w < numWays; w++)
            if (!cache[wantSet, w].valid) empty.Add(w);

        if (empty.Count > 0)
        {
            bool ok = empty.Contains(clickedWay);
            why = ok ? $"Set {wantSet} had a free Way, so the block went into Way {clickedWay}."
                     : $"Way {clickedWay} already holds a block, but another Way in Set {wantSet} is empty. Choose an empty Way.";
            return ok ? ClickResult.Correct : ClickResult.WrongWay;
        }

        // 3) MISS and set is full -> must evict the Least Recently Used way.
        int lru = 0;
        for (int w = 1; w < numWays; w++)
            if (cache[wantSet, w].lastUsed < cache[wantSet, lru].lastUsed) lru = w;

        bool lruOk = clickedWay == lru;
        why = lruOk ? $"Set {wantSet} was full, so the block replaced the least recently used one (Way {lru})."
                    : $"Set {wantSet} is full, so the least recently used block must be replaced. That is Way {lru}.";
        return lruOk ? ClickResult.Correct : ClickResult.WrongWay;
    }

    void Say(string msg) { if (feedbackLabel) feedbackLabel.text = msg; Debug.Log(msg); }
}