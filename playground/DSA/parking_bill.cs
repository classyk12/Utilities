class ParkingBill
{
    public int GetBill(string arrival, string departure)
    {
        int arrivalFee = 2;
        int firstHourFee = 3;
        int otherHourFee = 4;
        int totalBill = 0;

        //time format is "HH:MM" eg 12:31 or 11:59
        TimeOnly arr = TimeOnly.ParseExact(arrival, "HH:mm");
        TimeOnly dep = TimeOnly.ParseExact(departure, "HH:mm");

        //assumptions are: arrival is earlier time before departure on the same day

        //entrance fee is 2
        var totalPakingHours = (dep - arr).Hours;
        var totalParkingMinutes = (dep - arr).Minutes;

        Console.WriteLine($"You parked for {totalPakingHours}hrs, {totalParkingMinutes}mins");

        if (totalPakingHours > 1)
        {
            //charge for the first full hour
            totalBill += firstHourFee;

            //charge for the remianing hours
            totalBill += (totalPakingHours - 1) * otherHourFee;

            //charge for the remaning minutes
            if (totalParkingMinutes > 1)
            {
                totalBill += otherHourFee;
            }
        }

        else
        {
            totalBill += firstHourFee;
        }

        //fee is 4: after the first full or partial hour for every hour
        var result = arrivalFee + totalBill;
        return result;
    }
}