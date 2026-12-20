using System.Collections;

public class Anagram
{
    public bool IsAnagram(string s, string t)
    {
        //cant be an anagram if the two strings are not the same lenght
        if (s.Length != t.Length)
            return false;

        #region hashmaps
        var s_dict = s.ToDictionary(c => c.ToString());
        var t_dict = t.ToDictionary(t => t.ToString());

        return s_dict.Equals(t_dict);
        #endregion

        #region using sorting
        //you can only sort anything with a key/value or positions
        var s_array = s.ToCharArray();
        var t_array = t.ToCharArray();

        s_array.Sort();
        t_array.Sort();

        return s_array.SequenceEqual(t_array);
        #endregion
    }
}
