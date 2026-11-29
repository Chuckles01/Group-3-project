using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

public enum ClickResult { Correct, WrongSet, WrongWay }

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

    [Header("Scoring")]
    [SerializeField] int pointsCorrect = 100;
    [SerializeField] int pointsWrong = -50;   // negative = subtract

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
        UpdateScore();
        ShowNextAccess();
    }

    /// <summary>Each CacheSlotView registers itself here when the scene starts.</summary>
    public void RegisterSlot(CacheSlotView view) => slotViews[(view.setIndex, view.wayIndex)] = view;

    void UpdateScore() { if (scoreLabel) scoreLabel.text = $"Score: {score}"; }

    /// <summary>Called by the conveyor button. Returns true if a new address was issued
    /// (i.e. the current crate had been answered correctly), false if the press should be ignored.</summary>
    public bool NextCrate()
    {
        if (!awaitingNext) return false;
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
        if (breakdownLabel)
            breakdownLabel.text =
                $"{System.Convert.ToString(a, 2).PadLeft(addressBits, '0')}\n" +
                $"tag={Tag(a)}  set={SetIndex(a)}  offset={a & ((1 << offsetBits) - 1)}";
        awaitingClick = true;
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
            Say("Correct! " + why + " Press the conveyor button for the next crate.");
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
            Say((result == ClickResult.WrongSet ? "Wrong set. " : "Wrong way. ") + why);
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
            why = $"0x{addr:X2} has index bits = {wantSet}, so it belongs in Set {wantSet}.";
            return ClickResult.WrongSet;
        }

        // 1) HIT: tag already present in this set -> only that way is correct.
        for (int w = 0; w < numWays; w++)
        {
            if (cache[wantSet, w].valid && cache[wantSet, w].tag == tag)
            {
                bool ok = clickedWay == w;
                why = ok ? $"Cache hit in Set {wantSet}, Way {w}."
                         : $"Tag {tag} is already in Way {w} (a hit).";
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
            why = ok ? $"Miss; placed in empty Way {clickedWay}."
                     : "Miss; that way is occupied but an empty way is available.";
            return ok ? ClickResult.Correct : ClickResult.WrongWay;
        }

        // 3) MISS and set is full -> must evict the Least Recently Used way.
        int lru = 0;
        for (int w = 1; w < numWays; w++)
            if (cache[wantSet, w].lastUsed < cache[wantSet, lru].lastUsed) lru = w;

        bool lruOk = clickedWay == lru;
        why = lruOk ? $"Set full; evicted LRU Way {lru}."
                    : $"Set {wantSet} is full. LRU is Way {lru} (least recently used).";
        return lruOk ? ClickResult.Correct : ClickResult.WrongWay;
    }

    void Say(string msg) { if (feedbackLabel) feedbackLabel.text = msg; Debug.Log(msg); }
}