// using System;
// using System.Collections.Generic;

// public class Song
// {
//     private string name;
//     public Song NextSong { get; set; }

//     public Song(string name)
//     {
//         this.name = name;
//     }

//     public bool IsInRepeatingPlaylist()
//     {
//         throw new InvalidOperationException("Waiting to be implemented.");
//     }

//     public static void Main(string[] args)
//     {
//         Song first = new Song("Hello");
//         Song second = new Song("Eye of the tiger");

//         first.NextSong = second;
//         second.NextSong = first;

//         Console.WriteLine(first.IsInRepeatingPlaylist());
//     }
// }