using System;

public class MegaStore
{
    public enum DiscountType
    {
        Standard,
        Seasonal,
        Weight
    }

    public double GetDiscountedPrice(double cartWeight,
                                            double totalPrice,
                                            DiscountType discountType)
    {
        if (cartWeight <= 0)
        {
            return 0;
        }


        double actualDiscount;
        double discountedPrice;
        switch (discountType)
        {
            //standard(weight = any, discount = 6%)
            case DiscountType.Standard:
                actualDiscount = 0.06 * totalPrice;
                discountedPrice = totalPrice - actualDiscount;
                return discountedPrice;

            //seasonal (weight = any, discount = 12%)
            case DiscountType.Seasonal:
                actualDiscount = 0.12 * totalPrice;
                discountedPrice = totalPrice - actualDiscount;
                return discountedPrice;

            case DiscountType.Weight:
                //weight (weight 1-10, discount = 6%)
                if (cartWeight <= 10)
                {
                    actualDiscount = 0.06 * totalPrice;
                    discountedPrice = totalPrice - actualDiscount;
                    return discountedPrice;
                }

                //weight (weight 11 - n, dsicount = 18)
                else
                {
                    actualDiscount = 0.18 * totalPrice;
                    discountedPrice = totalPrice - actualDiscount;
                    return discountedPrice;
                }
        }

        return 0.0;
    }

}