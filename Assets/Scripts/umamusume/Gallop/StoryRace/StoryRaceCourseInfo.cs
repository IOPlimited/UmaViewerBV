namespace Gallop
{
    public sealed class StoryRaceCourseInfo
    {
        public int TrackId;
        public int Distance;
        public int Ground;
        public int Around;
        public int Turn;
        public int RunUp;
        public int Season;
        public int Time;
        public int ClockTime;
        public int Audience;
        public int Grade;
        public int StartGate;
        public int StartGatePanel;
        public int GoalGate;
        public int GoalFlower;
        public bool EnableHalfGate;
        public int GateLampType;
        public int BoardConditionType;
        public int FootSmokeColorType;
        // RaceTrackFootSmokeColorType.LightProbeOnlyNight and RaceDefine.Time.Night.
        internal bool UseFootSmokeProbe => FootSmokeColorType == 2 && Time == 4;
        public int[] FenceNumbers = System.Array.Empty<int>();
        // RaceLoaderCourseAudience.GetAudienceTypeWithoutOverwrite, normal race branch.
        public int AudienceType => Audience != 0 ? Audience : Grade switch
        {
            100 or 200 => 3,
            300 or 900 => 2,
            _ => 1
        };
        public int DistanceWithRunUp => Distance + RunUp;

        // ResourcePath.GetLanePath/GetRoundLanePath select Story path type 1.
        public string LanePath => Lane(1);
        public string OverRunPath => OverRun(1);
        internal string Lane(int type) => $"race/course/{TrackId:D4}/pos/an_pos_race{TrackId:D4}_00_{Distance:D4}_{Ground - 1:D2}_{Around - 1}_{type}";
        internal string OverRun(int type) => $"race/course/{TrackId:D4}/pos/an_pos_race{TrackId:D4}_01_0000_{Ground - 1:D2}_0_{type}";
    }
}
