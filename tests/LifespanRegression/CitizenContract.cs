namespace Game.Citizens
{
    [System.Flags]
    public enum CitizenFlags { None = 0, Male = 1, Tourist = 2 }
    public enum CitizenAge { Child, Teen, Adult, Elderly }
    public struct Citizen
    {
        public CitizenFlags m_State;
        public ushort m_PseudoRandom;
        public byte m_Health;
        public byte m_LeisureData;
        private CitizenAge age;
        public void SetAge(CitizenAge value) => age = value;
        public CitizenAge GetAge() => age;
        public int GetLeisureCounter() => m_LeisureData & 15;
        public int GetLeisureQuality() => (m_LeisureData >> 4) & 15;
        public void SetLeisureCounter(int value) => m_LeisureData = (byte)((m_LeisureData & 240) | System.Math.Clamp(value, 0, 15));
        public void SetLeisureQuality(int value) => m_LeisureData = (byte)((m_LeisureData & 15) | (System.Math.Clamp(value, 0, 15) << 4));
    }
}

namespace Game.Companies
{
    public struct Workplaces
    {
        public int m_Uneducated, m_PoorlyEducated, m_Educated, m_WellEducated, m_HighlyEducated;
        public int this[int index]
        {
            get => index switch
            {
                0 => m_Uneducated, 1 => m_PoorlyEducated, 2 => m_Educated,
                3 => m_WellEducated, 4 => m_HighlyEducated,
                _ => throw new System.IndexOutOfRangeException()
            };
            set
            {
                switch (index)
                {
                    case 0: m_Uneducated = value; break;
                    case 1: m_PoorlyEducated = value; break;
                    case 2: m_Educated = value; break;
                    case 3: m_WellEducated = value; break;
                    case 4: m_HighlyEducated = value; break;
                    default: throw new System.IndexOutOfRangeException();
                }
            }
        }
    }
}
