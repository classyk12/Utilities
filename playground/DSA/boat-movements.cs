// using System;

// public class BoatMovements
// {
//     public static bool CanTravelTo(bool[,] gameMatrix, int fromRow, int fromColumn, int toRow, int toColumn)
//     {
//         throw new NotImplementedException("Waiting to be implemented");
//     }

//     public static void Main()
//     {
//         bool[,] gameMatrix =
//         {
//             {false, true,  true,  false, false, false},
//             {true,  true,  true,  false, false, false},
//             {true,  true,  true,  true,  true,  true},
//             {false, true,  true,  false, true,  true},
//             {false, true,  true,  true,  false, true},
//             {false, false, false, false, false, false},
//         };

//         Console.WriteLine(CanTravelTo(gameMatrix, 3, 2, 2, 2)); // true, Valid move
//         Console.WriteLine(CanTravelTo(gameMatrix, 3, 2, 3, 4)); // false, Can't travel through land
//         Console.WriteLine(CanTravelTo(gameMatrix, 3, 2, 6, 2)); // false, Out of bounds
//     }
// }