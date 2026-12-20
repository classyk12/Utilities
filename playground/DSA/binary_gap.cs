using System;
// you can also use other imports, for example:
// using System.Collections.Generic;

// you can write to stdout for debugging purposes, e.g.
// Console.WriteLine("this is a debug message");

class BinaryGap
{
    public int GetBinaryGapLenght(int N)
    {
        int totalGapCount = 0; // number of gaps found in total. This is the resuling one
        var binaryArrays = GetBinaryValues(N);
        int longest = 0;
        int current = 0;
        bool seenOne = false;


        if (binaryArrays.Count == 0)
        {
            return 0;
        }

        foreach (var item in binaryArrays)
        {
            if (item == 1)
            {
                longest = Math.Max(longest, current);
                current = 0;
                seenOne = true;
            }

            else if (seenOne)
            {
                current++;
            }
        }

        return longest;
    }

    private static int NewMethod(int totalGapCount, List<int> binaryArrays)
    {
        //exlude items with non binary representation
        if (binaryArrays.Contains(0) && binaryArrays.Contains(1))
        {
            int currentGapCount = 0; // number of gaps w have curretly found
            //check how many occurances of 0 we can find at a single time
            //Binaries
            // starts with 1 and ends with 1
            //starts with 1 and ends with 0
            //starts with 1 and has 0 and 1 before the end of the number list
            for (int j = 0; j <= binaryArrays.Count - 1; j++)
            {
                Console.WriteLine($"Current index is: {j}");
                var item = binaryArrays[j];
                if (item == 1)
                {
                    //look for all repeating 0s aaround it
                    for (int i = j; i <= binaryArrays.Count; i++)
                    {
                        int nextIndex = i + 1;
                        //prevent overflow
                        if (nextIndex < binaryArrays.Count)
                        {
                            var nextItem = binaryArrays.ElementAt(nextIndex);
                            //check the next item andn ensure its not out of range
                            if (nextItem == 0)
                            {
                                currentGapCount++;
                                Console.WriteLine($"Item found at index: {i} is {binaryArrays.ElementAt(i)}. Gap count is now {currentGapCount}");
                            }

                            //check if the next item after the currently read item is 1
                            if (binaryArrays.ElementAt(nextIndex + 1) == 1)
                            {
                                Console.WriteLine($"Found {binaryArrays.ElementAt(i++)} during gap count as index {i++}");
                                //we found a binary gap
                                if (currentGapCount > totalGapCount)
                                {
                                    Console.WriteLine($"CurrentGap {currentGapCount} is greater than the last totalGap {totalGapCount}");
                                    totalGapCount = currentGapCount;
                                    currentGapCount = 0;
                                    Console.WriteLine($"Total Gap count is now {totalGapCount}");
                                }
                                continue;
                            }

                            else
                            {
                                //no binary gaps found
                                //eg: 100000
                                Console.WriteLine($"Found edge case so returning 0");
                                continue;
                            }
                        }
                    }
                }

            }
        }

        return totalGapCount;
    }

    private List<int> GetBinaryValues(int N)
    {
        List<int> binaryArrays = new List<int>();
        int lastValue = N; //this is thelast value we want to hit before we decide to stop dividing

        while (lastValue > 1) //keep dividing until the last value is 1
        {
            var (quotient, remainder) = Math.DivRem(lastValue, 2);
            binaryArrays.Add(remainder);
            lastValue = quotient;
        }

        if (lastValue == 1)
        {
            binaryArrays.Add(lastValue);
        }

        //reverse the array first
        binaryArrays.Reverse();

        return binaryArrays;
    }
}
