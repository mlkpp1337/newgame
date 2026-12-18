namespace Route
{
    // PCG32, matching Godot's RandomNumberGenerator and integer vector hashes.
    public sealed class RouteRandom
    {
        const ulong Inc=2885390081777926815UL;
        ulong state;
        public RouteRandom(uint seed){state=Inc+seed;Next();}
        uint Next()
        {
            ulong s=state;
            state=unchecked(s*6364136223846793005UL+Inc);
            uint x=(uint)(((s>>18)^s)>>27);
            int rot=(int)(s>>59);
            return (x>>rot)|(x<<(-rot&31));
        }
        public int Int(int min,int max)
        {
            uint n=(uint)(max-min+1),r;
            do r=Next();while(r<unchecked(0u-n)%n);
            return min+(int)(r%n);
        }
        public float Range(float a,float b)
        {
            uint bits=Next();
            if(bits==0)return a;
            float scale=1f/4294967296f;
            while(bits<0x80000000){bits<<=1;scale*=.5f;}
            return a+(b-a)*((Next()|0x80000001u)*scale);
        }
        static uint Mix(uint h,uint k)
        {
            unchecked {
                k*=0xcc9e2d51;
                h^=((k<<15)|(k>>17))*0x1b873593;
                return ((h<<13)|(h>>19))*5+0xe6546b64;
            }
        }
        public static uint Hash(int seed,int strip,bool lot=false)
        {
            unchecked {
                uint h=Mix(Mix(0x7f07c65,(uint)seed),(uint)strip);
                if(lot)h=Mix(h,13);
                h=(h^(h>>16))*0x85ebca6b;
                h=(h^(h>>13))*0xc2b2ae35;
                return h^(h>>16);
            }
        }
    }
}

