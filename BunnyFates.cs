using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Mercury;

/// <summary>
/// A bunny FATE (the one that hands out the treasure-finding bunny): where it is, and the world (X, Z)
/// spots its bunny's coffer can appear at.
/// </summary>
public sealed record BunnyFate(uint FateId, string Name, FieldZone Zone, string Area, Vector2 Position, IReadOnlyList<Vector2> Coffers);

/// <summary>
/// The five bunny FATEs (Fate sheet rows 1367, 1368, 1407, 1408 and 1425). Each comes back
/// 530 to 1000 seconds after it ends; Mercury times it from the moment the FateTracker sees it end,
/// so a FATE that ended before you arrived shows as unknown.
///
/// The coffer spots and respawn window come from Kyuuso's Eureka Suite plugin. The server spawns the
/// coffers, so they aren't in the game's layout files.
/// </summary>
public static class BunnyFates
{
    public const int MinRespawnSeconds = 530;
    public const int MaxRespawnSeconds = 1000;

    public static readonly IReadOnlyList<BunnyFate> All = new[]
    {
        new BunnyFate(1367, "Down the Rabbit Hole", FieldZone.Pagos, "South", new(-168.20723f, 304.78036f), new Vector2[]
            {
                new(-737.8369f, 143.3176f), new(-651.9872f, 85.1839f), new(-606.5342f, 143.02383f), new(-589.4037f, 15.37505f),
                new(-430.1872f, 60.50428f), new(-386.33823f, 468.21628f), new(-340.4522f, 425.2418f), new(-298.347f, 450.374f),
                new(-289.462f, -178.6195f), new(-285.1725f, -245.163f), new(-283.3895f, -337.2024f), new(-259.90164f, -139.11661f),
                new(-257.5845f, -67.44543f), new(-222.8215f, -370.6961f), new(-222.4405f, -69.52717f), new(-199.5562f, -154.88f),
                new(-175.5653f, -237.659f), new(-158.7989f, -200.3996f), new(-147.99794f, -282.92133f), new(292.9121f, 15.70983f),
                new(351.9018f, 115.0498f), new(398.6197f, -15.59305f), new(445.4254f, 188.4324f), new(476.741f, 421.0621f),
                new(487.0211f, 291.6779f), new(514.9791f, 139.7072f), new(516.052f, -37.79275f), new(530.7849f, 230.5152f),
                new(543.909f, 355.7726f), new(631.0588f, 317.3849f), new(643.9543f, 117.7415f),
            }),
        new BunnyFate(1368, "Curiouser and Curiouser", FieldZone.Pagos, "North", new(-45.060673f, -10.444342f), new Vector2[]
            {
                new(-834.3569f, -289.3059f), new(-765.2896f, -159.5746f), new(-693.0172f, 35.83006f), new(-665.1354f, -355.8533f),
                new(-660.2762f, -221.7502f), new(-631.2686f, -450.9197f), new(-567.9847f, -580.3564f), new(-531.0604f, -75.66094f),
                new(-358.4612f, -195.9099f), new(-341.6468f, -87.59322f), new(-60.76746f, -346.5658f), new(-50.49114f, -398.8157f),
                new(51.2085f, 140.7099f), new(104.5841f, -341.0629f), new(121.1856f, -416.6242f), new(147.8505f, 196.705f),
                new(258.8517f, 171.4124f), new(300.4921f, 89.64095f), new(383.1363f, -180.7012f), new(422.8629f, -68.52699f),
                new(434.687f, -289.311f), new(462.8273f, -230.8436f), new(536.8254f, -243.9232f), new(562.9125f, -148.1824f),
                new(583.9424f, -87.14241f), new(671.0728f, -242.9718f), new(713.2711f, -326.9075f), new(734.861f, -284.3216f),
                new(817.1915f, -276.2072f),
            }),
        new BunnyFate(1407, "We're All Mad Here", FieldZone.Pyros, "South", new(123.93088f, 235.71927f), new Vector2[]
            {
                new(-469.8102f, 441.7094f), new(-464.4484f, 419.2033f), new(-438.3944f, 400.7463f), new(-340.1021f, 384.9267f),
                new(-198.2953f, 477.8044f), new(-197.1622f, 599.0419f), new(-189.47908f, 323.32883f), new(-150.4335f, 451.7729f),
                new(-105.5926f, 686.5082f), new(-38.89164f, 504.8099f), new(-38.375523f, 354.2082f), new(-11.6334f, 601.2862f),
                new(2.4903228f, 411.15732f), new(32.1309f, 689.94055f), new(92.81797f, 825.0632f), new(146.3309f, 756.0107f),
                new(156.9551f, 704.1921f), new(157.0789f, 841.5557f), new(184.4552f, 617.2846f), new(248.7603f, 118.5381f),
                new(280.35367f, 754.38336f), new(293.8393f, 531.169f), new(310.4404f, 567.1605f), new(367.9469f, 639.2587f),
                new(371.0945f, 491.7239f), new(378.1241f, 287.1851f), new(432.9954f, 568.7686f), new(448.9699f, 457.0699f),
                new(460.4148f, 311.0332f), new(469.0294f, 535.0562f),
            }),
        new BunnyFate(1408, "Uncommon Nonsense", FieldZone.Pyros, "North", new(172.66713f, -514.0787f), new Vector2[]
            {
                new(-628.2433f, -319.8876f), new(-611.952f, -232.7007f), new(-518.2347f, -247.2683f), new(-457.8732f, -367.8863f),
                new(-412.5399f, -304.7147f), new(-405.1931f, -700.382f), new(-404.9317f, -574.5485f), new(-339.9076f, -476.6447f),
                new(-244.1402f, -691.2558f), new(-233.8513f, -374.3894f), new(-222.2047f, -553.8273f), new(-125.8165f, -333.8782f),
                new(-70.91751f, -193.4458f), new(-52.02663f, -299.5649f), new(-43.11547f, -399.562f), new(-13.58441f, -706.9113f),
                new(121.6145f, -483.2627f), new(148.159f, -612.4835f), new(206.4645f, -280.9397f), new(352.7195f, -249.7375f),
                new(372.5202f, -463.6187f), new(421.3589f, -683.5093f), new(432.8823f, -228.2652f), new(430.1118f, -413.4186f),
                new(447.6103f, -341.5857f), new(536.2314f, -473.6654f), new(543.4789f, -559.8126f), new(549.6398f, -671.2271f),
                new(664.5829f, -104.6262f), new(836.0986f, -396.1939f),
            }),
        new BunnyFate(1425, "Drink Me", FieldZone.Hydatos, "", new(-369.96432f, -477.4539f), new Vector2[]
            {
                new(-933.6184f, -736.6334f), new(-920.3497f, -172.3633f), new(-863.5947f, -440.51706f), new(-812.4462f, -936.0333f),
                new(-799.7302f, -109.44379f), new(-678.84076f, -366.4915f), new(-665.98303f, -589.6073f), new(-614.0915f, -872.6113f),
                new(-562.175f, -13.687779f), new(-438.47156f, -682.6366f), new(-350.35544f, -108.943886f), new(-322.95847f, -730.7684f),
                new(-182.39871f, -591.2992f), new(-159.06465f, -44.438065f), new(8.371242f, -368.8599f), new(122.10202f, -616.178f),
                new(140.43747f, 12.449963f), new(172.5284f, -349.57162f), new(226.80516f, -886.2001f), new(287.7519f, -519.0092f),
                new(344.52988f, -212.5871f), new(368.69495f, -400.701f), new(467.72028f, -710.6624f), new(580.4015f, -80.38016f),
                new(659.8676f, -732.67096f), new(671.42645f, -341.5508f), new(832.6055f, -520.9632f), new(843.4305f, -7.3525977f),
                new(851.3032f, -883.74927f), new(872.1447f, -237.8645f),
            }),
    };

    public static IReadOnlyList<BunnyFate> For(FieldZone zone) => All.Where(b => b.Zone == zone).ToArray();

    public static BunnyFate? ById(uint fateId) => All.FirstOrDefault(b => b.FateId == fateId);
}
