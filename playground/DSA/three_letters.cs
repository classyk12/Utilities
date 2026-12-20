using System;

public class ThreeLetters
{
    public string GetLetters(int As, int Bs)
    {
        string[] result = [];
        string a = "a";
        string b = "b";
        string[] allA = new string[As];
        Array.Fill(allA, a);

        string[] allB = new string[Bs];
        Array.Fill(allB, b);

        for (int i = 0; i < As; i++)
        {
            for (int j = 0; j < Bs; j++)
            {

            }
        }

        ///aaa, bbb not allowed. any other pattern is fine


        return result.ToString();
    }

}