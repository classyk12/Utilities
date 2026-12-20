public class Solution
{
    public bool hasDuplicate(int[] nums)
    {
        var distinct = nums.Distinct();
        return distinct.Count() != nums.Length;
    }
}