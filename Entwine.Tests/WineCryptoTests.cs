using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// Pairing on a computer whose system has no crypto for it, as a Linux player's under Wine: Entwine's own P-256 key
/// exchange and AES-256-GCM against published answers and against Windows' own, bad keys refused, whole pairings
/// between the two kinds of computer, and what the log says when the system's crypto fails.
/// </summary>
internal static class WineCryptoTests
{
    private const string Aria = "Aria Vale@73";
    private const string Mira = "Mira Sol@42";

    private static readonly byte[] KeyStart = Convert.FromHexString("3059301306072a8648ce3d020106082a8648ce3d030107034200" + "04");

    private static readonly List<string> Heard = new();

    public static void Run(T t)
    {
        var (pause, patience) = (PairingSession.Pause, PairingSession.Patience);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairingSession.Patience = TimeSpan.FromSeconds(8);
        PairLog.To = line =>
        {
            lock (Heard)
                Heard.Add(line);
        };

        try
        {
            KeyAnswers(t);
            CipherAnswers(t);
            BadKeys(t);
            AgainstWindows(t);
            Choosing(t);
            WholePairings(t);
            WhenTheSystemFails(t);
        }
        finally
        {
            SystemCrypto.ForceOwn = false;
            PairKey.SystemMaker = null;
            SystemCrypto.Reset();
            PairLog.To = null;
            (PairingSession.Pause, PairingSession.Patience) = (pause, patience);
        }
    }

    private static byte[] Hex(string hex) => Convert.FromHexString(hex);

    private static byte[] Key(string x, string y) => KeyStart.Concat(Hex(x)).Concat(Hex(y)).ToArray();

    /// <summary> Windows' own shared value of a private key (32 bytes, big-endian) with a public key. </summary>
    private static byte[] WindowsAgree(byte[] scalar, byte[] theirKey)
    {
        using var mine = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = scalar });
        return PairKey.SystemAgree(mine, theirKey);
    }

    /// <summary> Windows' own public key of a private key. </summary>
    private static byte[] WindowsPublic(byte[] scalar)
    {
        using var key = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = scalar });
        return key.ExportSubjectPublicKeyInfo();
    }

    private static List<string> Since(int from)
    {
        lock (Heard)
            return Heard.Skip(from).ToList();
    }

    private static int Mark()
    {
        lock (Heard)
            return Heard.Count;
    }

    // NIST CAVP, SP 800-56A "ECC CDH Primitive" (KAS_ECC_CDH_PrimitiveTest.txt), section [P-256]: the other side's
    // point, our private key, our public key, and the shared value.
    private static readonly (string QCAVSx, string QCAVSy, string dIUT, string QIUTx, string QIUTy, string ZIUT)[] Cavp =
    [
        ("700c48f77f56584c5cc632ca65640db91b6bacce3a4df6b42ce7cc838833d287", "db71e509e3fd9b060ddb20ba5c51dcc5948d46fbf640dfe0441782cab85fa4ac", "7d7dc5f71eb29ddaf80d6214632eeae03d9058af1fb6d22ed80badb62bc1a534", "ead218590119e8876b29146ff89ca61770c4edbbf97d38ce385ed281d8a6b230", "28af61281fd35e2fa7002523acc85a429cb06ee6648325389f59edfce1405141", "46fc62106420ff012e54a434fbdd2d25ccc5852060561e68040dd7778997bd7b"),
        ("809f04289c64348c01515eb03d5ce7ac1a8cb9498f5caa50197e58d43a86a7ae", "b29d84e811197f25eba8f5194092cb6ff440e26d4421011372461f579271cda3", "38f65d6dce47676044d58ce5139582d568f64bb16098d179dbab07741dd5caf5", "119f2f047902782ab0c9e27a54aff5eb9b964829ca99c06b02ddba95b0a3f6d0", "8f52b726664cac366fc98ac7a012b2682cbd962e5acb544671d41b9445704d1d", "057d636096cb80b67a8c038c890e887d1adfa4195e9b3ce241c8a778c59cda67"),
        ("a2339c12d4a03c33546de533268b4ad667debf458b464d77443636440ee7fec3", "ef48a3ab26e20220bcda2c1851076839dae88eae962869a497bf73cb66faf536", "1accfaf1b97712b85a6f54b148985a1bdc4c9bec0bd258cad4b3d603f49f32c8", "d9f2b79c172845bfdb560bbb01447ca5ecc0470a09513b6126902c6b4f8d1051", "f815ef5ec32128d3487834764678702e64e164ff7315185e23aff5facd96d7bc", "2d457b78b4614132477618a5b077965ec90730a8c81a1c75d6d4ec68005d67ec"),
        ("df3989b9fa55495719b3cf46dccd28b5153f7808191dd518eff0c3cff2b705ed", "422294ff46003429d739a33206c8752552c8ba54a270defc06e221e0feaf6ac4", "207c43a79bfee03db6f4b944f53d2fb76cc49ef1c9c4d34d51b6c65c4db6932d", "24277c33f450462dcb3d4801d57b9ced05188f16c28eda873258048cd1607e0d", "c4789753e2b1f63b32ff014ec42cd6a69fac81dfe6d0d6fd4af372ae27c46f88", "96441259534b80f6aee3d287a6bb17b5094dd4277d9e294f8fe73e48bf2a0024"),
        ("41192d2813e79561e6a1d6f53c8bc1a433a199c835e141b05a74a97b0faeb922", "1af98cc45e98a7e041b01cf35f462b7562281351c8ebf3ffa02e33a0722a1328", "59137e38152350b195c9718d39673d519838055ad908dd4757152fd8255c09bf", "a8c5fdce8b62c5ada598f141adb3b26cf254c280b2857a63d2ad783a73115f6b", "806e1aafec4af80a0d786b3de45375b517a7e5b51ffb2c356537c9e6ef227d4a", "19d44c8d63e8e8dd12c22a87b8cd4ece27acdde04dbf47f7f27537a6999a8e62"),
        ("33e82092a0f1fb38f5649d5867fba28b503172b7035574bf8e5b7100a3052792", "f2cf6b601e0a05945e335550bf648d782f46186c772c0f20d3cd0d6b8ca14b2f", "f5f8e0174610a661277979b58ce5c90fee6c9b3bb346a90a7196255e40b132ef", "7b861dcd2844a5a8363f6b8ef8d493640f55879217189d80326aad9480dfc149", "c4675b45eeb306405f6c33c38bc69eb2bdec9b75ad5af4706aab84543b9cc63a", "664e45d5bba4ac931cd65d52017e4be9b19a515f669bea4703542a2c525cd3d3"),
        ("6a9e0c3f916e4e315c91147be571686d90464e8bf981d34a90b6353bca6eeba7", "40f9bead39c2f2bcc2602f75b8a73ec7bdffcbcead159d0174c6c4d3c5357f05", "3b589af7db03459c23068b64f63f28d3c3c6bc25b5bf76ac05f35482888b5190", "9fb38e2d58ea1baf7622e96720101cae3cde4ba6c1e9fa26d9b1de0899102863", "d5561b900406edf50802dd7d73e89395f8aed72fba0e1d1b61fe1d22302260f0", "ca342daa50dc09d61be7c196c85e60a80c5cb04931746820be548cdde055679d"),
        ("a9c0acade55c2a73ead1a86fb0a9713223c82475791cd0e210b046412ce224bb", "f6de0afa20e93e078467c053d241903edad734c6b403ba758c2b5ff04c9d4229", "d8bf929a20ea7436b2461b541a11c80e61d826c0a4c9d322b31dd54e7f58b9c8", "20f07631e4a6512a89ad487c4e9d63039e579cb0d7a556cb9e661cd59c1e7fa4", "6de91846b3eee8a5ec09c2ab1f41e21bd83620ccdd1bdce3ab7ea6e02dd274f5", "35aa9b52536a461bfde4e85fc756be928c7de97923f0416c7a3ac8f88b3d4489"),
        ("94e94f16a98255fff2b9ac0c9598aac35487b3232d3231bd93b7db7df36f9eb9", "d8049a43579cfa90b8093a94416cbefbf93386f15b3f6e190b6e3455fedfe69a", "0f9883ba0ef32ee75ded0d8bda39a5146a29f1f2507b3bd458dbea0b2bb05b4d", "abb61b423be5d6c26e21c605832c9142dc1dfe5a5fff28726737936e6fbf516d", "733d2513ef58beab202090586fac91bf0fee31e80ab33473ab23a2d89e58fad6", "605c16178a9bc875dcbff54d63fe00df699c03e8a888e9e94dfbab90b25f39b4"),
        ("e099bf2a4d557460b5544430bbf6da11004d127cb5d67f64ab07c94fcdf5274f", "d9c50dbe70d714edb5e221f4e020610eeb6270517e688ca64fb0e98c7ef8c1c5", "2beedb04b05c6988f6a67500bb813faf2cae0d580c9253b6339e4a3337bb6c08", "3d63e429cb5fa895a9247129bf4e48e89f35d7b11de8158efeb3e106a2a87395", "0cae9e477ef41e7c8c1064379bb7b554ddcbcae79f9814281f1e50f0403c61f3", "f96e40a1b72840854bb62bc13c40cc2795e373d4e715980b261476835a092e0b"),
        ("f75a5fe56bda34f3c1396296626ef012dc07e4825838778a645c8248cff01658", "33bbdf1b1772d8059df568b061f3f1122f28a8d819167c97be448e3dc3fb0c3c", "77c15dcf44610e41696bab758943eff1409333e4d5a11bbe72c8f6c395e9f848", "ad5d13c3db508ddcd38457e5991434a251bed49cf5ddcb59cdee73865f138c9f", "62cec1e70588aa4fdfc7b9a09daa678081c04e1208b9d662b8a2214bf8e81a21", "8388fa79c4babdca02a8e8a34f9e43554976e420a4ad273c81b26e4228e9d3a3"),
        ("2db4540d50230756158abf61d9835712b6486c74312183ccefcaef2797b7674d", "62f57f314e3f3495dc4e099012f5e0ba71770f9660a1eada54104cdfde77243e", "42a83b985011d12303db1a800f2610f74aa71cdf19c67d54ce6c9ed951e9093e", "ab48caa61ea35f13f8ed07ffa6a13e8db224dfecfae1a7df8b1bb6ebaf0cb97d", "1274530ca2c385a3218bddfbcbf0b4024c9badd5243bff834ebff24a8618dccb", "72877cea33ccc4715038d4bcbdfe0e43f42a9e2c0c3b017fc2370f4b9acbda4a"),
        ("cd94fc9497e8990750309e9a8534fd114b0a6e54da89c4796101897041d14ecb", "c3def4b5fe04faee0a11932229fff563637bfdee0e79c6deeaf449f85401c5c4", "ceed35507b5c93ead5989119b9ba342cfe38e6e638ba6eea343a55475de2800b", "9a8cd9bd72e71752df91440f77c547509a84df98114e7de4f26cdb39234a625d", "d07cfc84c8e144fab2839f5189bb1d7c88631d579bbc58012ed9a2327da52f62", "e4e7408d85ff0e0e9c838003f28cdbd5247cdce31f32f62494b70e5f1bc36307"),
        ("15b9e467af4d290c417402e040426fe4cf236bae72baa392ed89780dfccdb471", "cdf4e9170fb904302b8fd93a820ba8cc7ed4efd3a6f2d6b05b80b2ff2aee4e77", "43e0e9d95af4dc36483cdd1968d2b7eeb8611fcce77f3a4e7d059ae43e509604", "f989cf8ee956a82e7ebd9881cdbfb2fd946189b08db53559bc8cfdd48071eb14", "5eff28f1a18a616b04b7d337868679f6dd84f9a7b3d7b6f8af276c19611a541d", "ed56bcf695b734142c24ecb1fc1bb64d08f175eb243a31f37b3d9bb4407f3b96"),
        ("49c503ba6c4fa605182e186b5e81113f075bc11dcfd51c932fb21e951eee2fa1", "8af706ff0922d87b3f0c5e4e31d8b259aeb260a9269643ed520a13bb25da5924", "b2f3600df3368ef8a0bb85ab22f41fc0e5f4fdd54be8167a5c3cd4b08db04903", "69c627625b36a429c398b45c38677cb35d8beb1cf78a571e40e99fe4eac1cd4e", "81690112b0a88f20f7136b28d7d47e5fbc2ada3c8edd87589bc19ec9590637bd", "bc5c7055089fc9d6c89f83c1ea1ada879d9934b2ea28fcf4e4a7e984b28ad2cf"),
        ("19b38de39fdd2f70f7091631a4f75d1993740ba9429162c2a45312401636b29c", "09aed7232b28e060941741b6828bcdfa2bc49cc844f3773611504f82a390a5ae", "4002534307f8b62a9bf67ff641ddc60fef593b17c3341239e95bdb3e579bfdc8", "5fe964671315a18aa68a2a6e3dd1fde7e23b8ce7181471cfac43c99e1ae80262", "d5827be282e62c84de531b963884ba832db5d6b2c3a256f0e604fe7e6b8a7f72", "9a4e8e657f6b0e097f47954a63c75d74fcba71a30d83651e3e5a91aa7ccd8343"),
        ("2c91c61f33adfe9311c942fdbff6ba47020feff416b7bb63cec13faf9b099954", "6cab31b06419e5221fca014fb84ec870622a1b12bab5ae43682aa7ea73ea08d0", "4dfa12defc60319021b681b3ff84a10a511958c850939ed45635934ba4979147", "c9b2b8496f1440bd4a2d1e52752fd372835b364885e154a7dac49295f281ec7c", "fbe6b926a8a4de26ccc83b802b1212400754be25d9f3eeaf008b09870ae76321", "3ca1fc7ad858fb1a6aba232542f3e2a749ffc7203a2374a3f3d3267f1fc97b78"),
        ("a28a2edf58025668f724aaf83a50956b7ac1cfbbff79b08c3bf87dfd2828d767", "dfa7bfffd4c766b86abeaf5c99b6e50cb9ccc9d9d00b7ffc7804b0491b67bc03", "1331f6d874a4ed3bc4a2c6e9c74331d3039796314beee3b7152fcdba5556304e", "59e1e101521046ad9cf1d082e9d2ec7dd22530cce064991f1e55c5bcf5fcb591", "482f4f673176c8fdaa0bb6e59b15a3e47454e3a04297d3863c9338d98add1f37", "1aaabe7ee6e4a6fa732291202433a237df1b49bc53866bfbe00db96a0f58224f"),
        ("a2ef857a081f9d6eb206a81c4cf78a802bdf598ae380c8886ecd85fdc1ed7644", "563c4c20419f07bc17d0539fade1855e34839515b892c0f5d26561f97fa04d1a", "dd5e9f70ae740073ca0204df60763fb6036c45709bf4a7bb4e671412fad65da3", "30b9db2e2e977bcdc98cb87dd736cbd8e78552121925cf16e1933657c2fb2314", "6a45028800b81291bce5c2e1fed7ded650620ebbe6050c6f3a7f0dfb4673ab5c", "430e6a4fba4449d700d2733e557f66a3bf3d50517c1271b1ddae1161b7ac798c"),
        ("ccd8a2d86bc92f2e01bce4d6922cf7fe1626aed044685e95e2eebd464505f01f", "e9ddd583a9635a667777d5b8a8f31b0f79eba12c75023410b54b8567dddc0f38", "5ae026cfc060d55600717e55b8a12e116d1d0df34af831979057607c2d9c2f76", "46c9ebd1a4a3c8c0b6d572b5dcfba12467603208a9cb5d2acfbb733c40cf6391", "46c913a27d044185d38b467ace011e04d4d9bbbb8cb9ae25fa92aaf15a595e86", "1ce9e6740529499f98d1f1d71329147a33df1d05e4765b539b11cf615d6974d3"),
        ("c188ffc8947f7301fb7b53e36746097c2134bf9cc981ba74b4e9c4361f595e4e", "bf7d2f2056e72421ef393f0c0f2b0e00130e3cac4abbcc00286168e85ec55051", "b601ac425d5dbf9e1735c5e2d5bdb79ca98b3d5be4a2cfd6f2273f150e064d9d", "7c9e950841d26c8dde8994398b8f5d475a022bc63de7773fcf8d552e01f1ba0a", "cc42b9885c9b3bee0f8d8c57d3a8f6355016c019c4062fa22cff2f209b5cc2e1", "4690e3743c07d643f1bc183636ab2a9cb936a60a802113c49bb1b3f2d0661660"),
        ("317e1020ff53fccef18bf47bb7f2dd7707fb7b7a7578e04f35b3beed222a0eb6", "09420ce5a19d77c6fe1ee587e6a49fbaf8f280e8df033d75403302e5a27db2ae", "fefb1dda1845312b5fce6b81b2be205af2f3a274f5a212f66c0d9fc33d7ae535", "38b54db85500cb20c61056edd3d88b6a9dc26780a047f213a6e1b900f76596eb", "6387e4e5781571e4eb8ae62991a33b5dc33301c5bc7e125d53794a39160d8fd0", "30c2261bd0004e61feda2c16aa5e21ffa8d7e7f7dbf6ec379a43b48e4b36aeb0"),
        ("45fb02b2ceb9d7c79d9c2fa93e9c7967c2fa4df5789f9640b24264b1e524fcb1", "5c6e8ecf1f7d3023893b7b1ca1e4d178972ee2a230757ddc564ffe37f5c5a321", "334ae0c4693d23935a7e8e043ebbde21e168a7cba3fa507c9be41d7681e049ce", "3f2bf1589abf3047bf3e54ac9a95379bff95f8f55405f64eca36a7eebe8ffca7", "5212a94e66c5ae9a8991872f66a72723d80ec5b2e925745c456f5371943b3a06", "2adae4a138a239dcd93c243a3803c3e4cf96e37fe14e6a9b717be9599959b11c"),
        ("a19ef7bff98ada781842fbfc51a47aff39b5935a1c7d9625c8d323d511c92de6", "e9c184df75c955e02e02e400ffe45f78f339e1afe6d056fb3245f4700ce606ef", "2c4bde40214fcc3bfc47d4cf434b629acbe9157f8fd0282540331de7942cf09d", "29c0807f10cbc42fb45c9989da50681eead716daa7b9e91fd32e062f5eb92ca0", "ff1d6d1955d7376b2da24fe1163a271659136341bc2eb1195fc706dc62e7f34d", "2e277ec30f5ea07d6ce513149b9479b96e07f4b6913b1b5c11305c1444a1bc0b"),
        ("356c5a444c049a52fee0adeb7e5d82ae5aa83030bfff31bbf8ce2096cf161c4b", "57d128de8b2a57a094d1a001e572173f96e8866ae352bf29cddaf92fc85b2f92", "85a268f9d7772f990c36b42b0a331adc92b5941de0b862d5d89a347cbf8faab0", "9cf4b98581ca1779453cc816ff28b4100af56cf1bf2e5bc312d83b6b1b21d333", "7a5504fcac5231a0d12d658218284868229c844a04a3450d6c7381abe080bf3b", "1e51373bd2c6044c129c436e742a55be2a668a85ae08441b6756445df5493857"),
    ];

    private static void KeyAnswers(T t)
    {
        t.Check("own P-256: passes its own check, the example of RFC 5903 section 8.1", P256.SelfCheck());

        // RFC 5903 section 8.1, spelled out here as well: g^i, g^r, and the x of g^ir, from either side.
        var i = Hex("c88f01f510d9ac3f70a292daa2316de544e9aab8afe84049c62a9c57862d1433");
        var r = Hex("c6ef9c5d78ae012a011164acb397ce2088685d8f06bf9be0b283ab46476bee53");
        var gi = Key("dad0b65394221cf9b051e1feca5787d098dfe637fc90b9ef945d0c3772581180", "5271a0461cdb8252d61f1c456fa3e59ab1f45b33accf5f58389e0577b8990bb3");
        var gr = Key("d12dfb5289c8d4f81208b70270398c342296970a0bccb74c736fc7554494bf63", "56fbf3ca366cc23e8157854c13c58d6aac23f046ada30f8353e74f33039872ab");
        var gir = Hex("d6840f6b42f6edafd13116e0e12565202fef8e9ece7dce03812464d04b9442de");
        t.Check("own P-256, RFC 5903 8.1: g^i and g^r from i and r", P256.PublicKey(i).SequenceEqual(gi) && P256.PublicKey(r).SequenceEqual(gr));
        t.Check("own P-256, RFC 5903 8.1: the x of g^ir, both ways", P256.Agree(i, gr).SequenceEqual(gir) && P256.Agree(r, gi).SequenceEqual(gir));
        t.Check("Windows, RFC 5903 8.1: the same", WindowsPublic(i).SequenceEqual(gi) && WindowsAgree(i, gr).SequenceEqual(gir) && WindowsAgree(r, gi).SequenceEqual(gir));

        // NIST CAVP, every P-256 case: Entwine's own gives the published answers, and so does Windows.
        var (own, windows) = (0, 0);
        foreach (var (qx, qy, d, ux, uy, z) in Cavp)
        {
            var (theirs, ours, dIut, shared) = (Key(qx, qy), Key(ux, uy), Hex(d), Hex(z));
            if (P256.PublicKey(dIut).SequenceEqual(ours) && P256.Agree(dIut, theirs).SequenceEqual(shared))
                own++;
            else
                Console.WriteLine($"  own P-256 differs from NIST CAVP for dIUT {d[..8]}...");
            if (WindowsPublic(dIut).SequenceEqual(ours) && WindowsAgree(dIut, theirs).SequenceEqual(shared))
                windows++;
        }

        t.Check($"own P-256, NIST CAVP ECC CDH [P-256]: {own} of {Cavp.Length} cases give the published public key and shared value", own == Cavp.Length && Cavp.Length == 25);
        t.Check($"Windows, NIST CAVP ECC CDH [P-256]: {windows} of {Cavp.Length}", windows == Cavp.Length);

        // Wycheproof ecdh_secp256r1_test.json, test 1 ("normal case"), whose public key is in the exact 91-byte form.
        var wycheKey = Hex("3059301306072a8648ce3d020106082a8648ce3d03010703420004"
                           + "62d5bd3372af75fe85a040715d0f502428e07046868b0bfdfa61d731afe44f26ac333a93a9e70a81cd5a95b5bf8d13990eb741c8c38872b4a07d275a014e30cf");
        var wycheScalar = Hex("0612465c89a023ab17855b0a6bcebfd3febb53aef84138647b5352e02c10c346");
        var wycheShared = Hex("53020d908b0219328b658b525f26780e3ae12bcd952bb25a93bc0895e1714285");
        t.Check("own P-256, Wycheproof test 1: the published shared value, as Windows gives it",
            P256.Agree(wycheScalar, wycheKey).SequenceEqual(wycheShared) && WindowsAgree(wycheScalar, wycheKey).SequenceEqual(wycheShared));

        // How long it takes: a key and an agreement, as one attempt to pair needs.
        var watch = Stopwatch.StartNew();
        for (var k = 0; k < 20; k++)
        {
            using var key = PairKey.MakeOwn();
            key.Agree(gi);
        }

        var each = watch.Elapsed.TotalMilliseconds / 20;
        t.Check($"own P-256: a key and an agreement take {each:F1} ms", each < 100);
    }

    // The GCM specification's AES-256 cases with a 96-bit nonce (its test cases 13 to 16).
    private static readonly (string Key, string Nonce, string Plain, string Associated, string Cipher, string Tag)[] Gcm =
    [
        ("0000000000000000000000000000000000000000000000000000000000000000", "000000000000000000000000", "", "", "", "530f8afbc74536b9a963b4f1c4cb738b"),
        ("0000000000000000000000000000000000000000000000000000000000000000", "000000000000000000000000", "00000000000000000000000000000000", "", "cea7403d4d606b6e074ec5d3baf39d18", "d0d1c8a799996bf0265b98b5d48ab919"),
        ("feffe9928665731c6d6a8f9467308308feffe9928665731c6d6a8f9467308308", "cafebabefacedbaddecaf888",
            "d9313225f88406e5a55909c5aff5269a86a7a9531534f7da2e4c303d8a318a721c3c0c95956809532fcf0e2449a6b525b16aedf5aa0de657ba637b391aafd255", "",
            "522dc1f099567d07f47f37a32a84427d643a8cdcbfe5c0c97598a2bd2555d1aa8cb08e48590dbb3da7b08b1056828838c5f61e6393ba7a0abcc9f662898015ad", "b094dac5d93471bdec1a502270e3cc6c"),
        ("feffe9928665731c6d6a8f9467308308feffe9928665731c6d6a8f9467308308", "cafebabefacedbaddecaf888",
            "d9313225f88406e5a55909c5aff5269a86a7a9531534f7da2e4c303d8a318a721c3c0c95956809532fcf0e2449a6b525b16aedf5aa0de657ba637b39", "feedfacedeadbeeffeedfacedeadbeefabaddad2",
            "522dc1f099567d07f47f37a32a84427d643a8cdcbfe5c0c97598a2bd2555d1aa8cb08e48590dbb3da7b08b1056828838c5f61e6393ba7a0abcc9f662", "76fc6ece0f4e1768cddf8853bb2d551b"),
    ];

    private static void CipherAnswers(T t)
    {
        t.Check("own AES-GCM: passes its own check (FIPS 197 C.3, GCM test cases 14 and 16)", OwnGcm.SelfCheck());

        var (own, windows) = (0, 0);
        foreach (var (k, n, p, a, c, tag) in Gcm)
        {
            var (key, nonce, plain, associated, cipher, expected) = (Hex(k), Hex(n), Hex(p), Hex(a), Hex(c), Hex(tag));
            var (madeCipher, madeTag, opened) = (new byte[plain.Length], new byte[16], new byte[plain.Length]);
            OwnGcm.Encrypt(key, nonce, plain, madeCipher, madeTag, associated);
            if (madeCipher.SequenceEqual(cipher) && madeTag.SequenceEqual(expected) && OwnGcm.Decrypt(key, nonce, cipher, expected, opened, associated) && opened.SequenceEqual(plain))
                own++;

            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plain, madeCipher, madeTag, associated);
            if (madeCipher.SequenceEqual(cipher) && madeTag.SequenceEqual(expected))
                windows++;
        }

        t.Check($"own AES-GCM, GCM test cases 13 to 16: {own} of {Gcm.Length} give the published cipher and tag, and open again", own == Gcm.Length);
        t.Check($"Windows, the same cases: {windows} of {Gcm.Length}", windows == Gcm.Length);

        // Random boxes of every length from 0 to 100 bytes, and one of a live box's size: the same bytes as Windows, and each opens the other's.
        var same = 0;
        var crossed = 0;
        var refused = 0;
        var lengths = Enumerable.Range(0, 101).Append(320).ToArray();
        foreach (var length in lengths)
        {
            var (key, nonce, plain, associated) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(12), RandomNumberGenerator.GetBytes(length),
                RandomNumberGenerator.GetBytes(length % 37));
            var (ownCipher, ownTag, sysCipher, sysTag) = (new byte[length], new byte[16], new byte[length], new byte[16]);
            OwnGcm.Encrypt(key, nonce, plain, ownCipher, ownTag, associated);
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plain, sysCipher, sysTag, associated);
            if (ownCipher.SequenceEqual(sysCipher) && ownTag.SequenceEqual(sysTag))
                same++;

            var (byOwn, bySystem) = (new byte[length], new byte[length]);
            aes.Decrypt(nonce, ownCipher, ownTag, bySystem, associated);
            if (OwnGcm.Decrypt(key, nonce, sysCipher, sysTag, byOwn, associated) && byOwn.SequenceEqual(plain) && bySystem.SequenceEqual(plain))
                crossed++;

            // One bit changed anywhere, in the cipher, the tag or the associated data: refused.
            var bent = (byte[])ownTag.Clone();
            bent[length % 16] ^= 0x10;
            var bentAssociated = associated.Length > 0 ? (byte[])associated.Clone() : [1];
            bentAssociated[0] ^= 1;
            var bentCipher = (byte[])ownCipher.Clone();
            if (length > 0)
                bentCipher[length / 2] ^= 0x80;
            if (!OwnGcm.Decrypt(key, nonce, ownCipher, bent, byOwn, associated) && byOwn.All(b => b == 0) && !OwnGcm.Decrypt(key, nonce, ownCipher, ownTag, byOwn, bentAssociated)
                && (length == 0 || !OwnGcm.Decrypt(key, nonce, bentCipher, ownTag, byOwn, associated)))
                refused++;
        }

        t.Check($"own AES-GCM: {same} of {lengths.Length} random boxes (0 to 100 bytes, and 320) give the same bytes as Windows", same == lengths.Length);
        t.Check($"own AES-GCM: {crossed} of {lengths.Length} open with the other's", crossed == lengths.Length);
        t.Check($"own AES-GCM: {refused} of {lengths.Length} refuse one changed bit in the tag, the associated data or the cipher", refused == lengths.Length);

        // How long a live box takes.
        var (liveKey, liveNonce, livePlain, liveCipher, liveTag) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(12), new byte[320], new byte[320], new byte[16]);
        var watch = Stopwatch.StartNew();
        for (var k = 0; k < 200; k++)
            OwnGcm.Encrypt(liveKey, liveNonce, livePlain, liveCipher, liveTag, "address|live"u8);
        var each = watch.Elapsed.TotalMilliseconds * 1000 / 200;
        t.Check($"own AES-GCM: a live box takes {each:F0} µs", each < 2000);
    }

    /// <summary> A point on the curve with a small x, so that x + p still fits in 32 bytes. </summary>
    private static (BigInteger X, BigInteger Y) SmallPoint(BigInteger p, BigInteger b)
    {
        for (var x = BigInteger.Zero; ; x++)
        {
            var rhs = ((x * x * x - 3 * x + b) % p + p) % p;
            var y = BigInteger.ModPow(rhs, (p + 1) / 4, p);
            if (y * y % p == rhs)
                return (x, y);
        }
    }

    private static byte[] Bytes32(BigInteger value)
    {
        var bytes = new byte[32];
        var length = value.GetByteCount(isUnsigned: true);
        value.TryWriteBytes(bytes.AsSpan(32 - length), out _, isUnsigned: true, isBigEndian: true);
        return bytes;
    }

    private static void BadKeys(T t)
    {
        var p = new BigInteger(Hex("ffffffff00000001000000000000000000000000ffffffffffffffffffffffff"), isUnsigned: true, isBigEndian: true);
        var b = new BigInteger(Hex("5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b"), isUnsigned: true, isBigEndian: true);
        var scalar = P256.NewScalar();
        using var good = PairKey.OfScalar(scalar);
        using var system = PairKey.MakeSystem();
        var key = good.PublicKey;
        var (sx, sy) = SmallPoint(p, b);
        var small = KeyStart.Concat(Bytes32(sx)).Concat(Bytes32(sy)).ToArray();

        byte[] Changed(int at, byte value)
        {
            var copy = (byte[])key.Clone();
            copy[at] = value;
            return copy;
        }

        var offCurve = (byte[])key.Clone();
        offCurve[^1] ^= 1;
        var secp256k1 = KeyStart.Take(13).Concat(Hex("06052b8104000a")).ToArray();
        var bad = new (string Why, byte[] Key)[]
        {
            ("a point off the curve (y one off)", offCurve),
            ("the point (0, 0), which stands for infinity in some encodings", KeyStart.Concat(new byte[64]).ToArray()),
            ("infinity as the single byte 00", KeyStart[..^1].Concat(new byte[] { 0 }).ToArray()),
            ("x + p in place of x", KeyStart.Concat(Bytes32(sx + p)).Concat(Bytes32(sy)).ToArray()),
            ("x = p", KeyStart.Concat(Bytes32(p)).Concat(key[^32..]).ToArray()),
            ("y = p", KeyStart.Concat(key[27..59]).Concat(Bytes32(p)).ToArray()),
            ("x and y all ones", KeyStart.Concat(Enumerable.Repeat((byte)0xff, 64)).ToArray()),
            ("one byte short", key[..^1]),
            ("one byte long", key.Concat(new byte[] { 0 }).ToArray()),
            ("empty", []),
            ("compressed (02 and x only)", KeyStart[..^1].Concat(new byte[] { 0x02 }).Concat(key[27..59]).ToArray()),
            ("02 in place of 04, at full length", Changed(26, 0x02)),
            ("another curve's name", Changed(22, 0x22)),
            ("the curve secp256k1's name, at full length", secp256k1.Concat(key[secp256k1.Length..]).ToArray()),
            ("another kind of key's name", Changed(10, 0x01)),
            ("a wrong length in the header", Changed(1, 0x5a)),
            ("a junk first byte", Changed(0, 0x31)),
        };

        var (refusedOwn, refusedSystem) = (0, 0);
        foreach (var (why, badKey) in bad)
        {
            var (byOwn, bySystem) = (Throws(() => good.Agree(badKey)), Throws(() => system.Agree(badKey)));
            refusedOwn += byOwn ? 1 : 0;
            refusedSystem += bySystem ? 1 : 0;
            if (!byOwn || !bySystem)
                Console.WriteLine($"  not refused: {why}");
        }

        t.Check($"bad keys: {refusedOwn} of {bad.Length} refused by Entwine's own (off the curve, infinity, x or y >= p, wrong length, header or curve), each with a CryptographicException",
            refusedOwn == bad.Length);
        t.Check($"bad keys: {refusedSystem} of {bad.Length} refused the same way on a system key", refusedSystem == bad.Length);
        t.Check($"bad keys: a good point with a small x ({sx}) is still taken, with what Windows gives", !Throws(() => good.Agree(small)) && !Throws(() => system.Agree(small))
                                                                                                      && good.Agree(small).SequenceEqual(WindowsAgree(scalar, small)));
        t.Check("bad keys: a private key of 0, of n, or of the wrong length is refused",
            Throws(() => P256.PublicKey(new byte[32])) && Throws(() => P256.PublicKey(Hex("ffffffff00000000ffffffffffffffffbce6faada7179e84f3b9cac2fc632551")))
            && Throws(() => P256.PublicKey(new byte[31])));
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (CryptographicException)
        {
            return true;
        }
    }

    // Private keys found once with Entwine's own and held to Windows here: the edges where a byte of zeros must be kept.
    // The first gives a public key whose x starts with 00, the second one whose y does; the third, with the fourth's
    // public key, a shared value that starts with 00.
    private static readonly string[] Edges =
    [
        "c3e2d821610fa28e24d503da78b77a3099f4700d2530ad25360072111f2dbfc5",
        "9e5fbd781b9ae907c56c97a858f307625b7509d76f8849cc24bd4978febe8735",
        "ddd4a48c2ea6586c9c25edcd0fde1b5ebd9c229bf3b86ac0dd8cdc4ab962e7ed",
        "2a1da291c2f3d851d09cc863e8ad4da1d2c0f0199e33864ee3f9bcdc6229eef1",
    ];

    private static void AgainstWindows(T t)
    {
        // Counted side by side on half the processor's threads: the arithmetic is slow and every round stands alone.
        const int rounds = 2000;
        const int sameKeys = 0, reread = 1, sameShared = 2, sameSecret = 3, zeroShared = 4, zeroKeys = 5;
        var counts = new int[6];
        var watch = Stopwatch.StartNew();
        Parallel.For(0, rounds, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, _ =>
        {
            void Count(int which, bool yes)
            {
                if (yes)
                    Interlocked.Increment(ref counts[which]);
            }

            // Windows makes one key, Entwine's own the other.
            using var windows = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var windowsPublic = windows.ExportSubjectPublicKeyInfo();
            var windowsScalar = windows.ExportParameters(true).D!;
            var ownScalar = P256.NewScalar();
            using var own = PairKey.OfScalar(ownScalar);

            // Public keys: each works out the other's from its private key, to the byte, and reads the other's back unchanged.
            Count(sameKeys, P256.PublicKey(windowsScalar).SequenceEqual(windowsPublic) && WindowsPublic(ownScalar).SequenceEqual(own.PublicKey));
            var (x, y) = P256.Read(windowsPublic);
            Count(reread, P256.Encode(x, y).SequenceEqual(windowsPublic));
            Count(zeroKeys, windowsPublic[27] == 0 || windowsPublic[59] == 0 || own.PublicKey[27] == 0 || own.PublicKey[59] == 0);

            // The shared value, each side with its own key and the other's public key.
            var byWindows = PairKey.SystemAgree(windows, own.PublicKey);
            var byOwn = own.Agree(windowsPublic);
            Count(sameShared, byOwn.Length == 32 && byOwn.SequenceEqual(byWindows));
            Count(zeroShared, byOwn[0] == 0);

            // And what pairing makes of it, one side Windows and the other Entwine's own: the same secret and words.
            var (nonceA, nonceB) = (RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(16));
            var (secretA, wordsA) = PairCrypto.Agree(own, own.PublicKey, nonceA, windowsPublic, nonceB, Aria, Mira);
            var (secretB, wordsB) = PairCrypto.Agree(PairKey.Of(windows), windowsPublic, nonceB, own.PublicKey, nonceA, Mira, Aria);
            Count(sameSecret, secretA.SequenceEqual(secretB) && wordsA.SequenceEqual(wordsB));
        });

        var seconds = watch.Elapsed.TotalSeconds;
        t.Check($"against Windows: {counts[sameKeys]} of {rounds} random key pairs give byte-identical public keys from the same private key, both ways", counts[sameKeys] == rounds);
        t.Check($"against Windows: {counts[reread]} of {rounds} Windows keys read back to the same 91 bytes ({counts[zeroKeys]} rounds had a coordinate starting with 00)", counts[reread] == rounds);
        t.Check($"against Windows: {counts[sameShared]} of {rounds} give the same shared value both ways ({counts[zeroShared]} started with 00)", counts[sameShared] == rounds);
        t.Check($"against Windows: {counts[sameSecret]} of {rounds} give the same pair secret and words with one side each ({seconds:F1} s for all)", counts[sameSecret] == rounds);

        // The edges, found once and kept: they must not wait for luck.
        var edges = Edges.Select(Hex).ToArray();
        var edgeChecks = edges.Length == 4
                         && P256.PublicKey(edges[0])[27] == 0 && P256.PublicKey(edges[0]).SequenceEqual(WindowsPublic(edges[0]))
                         && P256.PublicKey(edges[1])[59] == 0 && P256.PublicKey(edges[1]).SequenceEqual(WindowsPublic(edges[1]))
                         && P256.Agree(edges[2], P256.PublicKey(edges[3]))[0] == 0
                         && P256.Agree(edges[2], P256.PublicKey(edges[3])).SequenceEqual(WindowsAgree(edges[2], WindowsPublic(edges[3])));
        t.Check("against Windows: keys and a shared value that start with a byte of zeros come out the same, zeros kept", edgeChecks);
    }

    private static void Choosing(T t)
    {
        SystemCrypto.Reset();
        var from = Mark();
        var keys = SystemCrypto.Keys;
        var ownCipher = SystemCrypto.OwnCipher;
        var said = Since(from);
        t.Check("choosing, on Windows: the system's key exchange and lock are used", keys == CryptoSource.System && !ownCipher);
        t.Check("choosing, on Windows: said once each in the log, with the hashes' check first",
            said.Count == 3 && said[0] == "pairing: this computer's SHA-256, HMAC-SHA256 and HKDF give the right answers"
                            && said[1] == "pairing: this computer's P-256 key exchange works and is used" && said[2] == "pairing: this computer's AES-GCM works and is used");
        _ = SystemCrypto.Keys;
        _ = SystemCrypto.OwnCipher;
        t.Check("choosing: asked again, nothing more is said", Since(from).Count == 3);
        t.Check("choosing: this is no Wine", SystemCrypto.WineVersion() == null);

        SystemCrypto.ForceOwn = true;
        t.Check("choosing: forced, as a Linux player's computer, Entwine's own are used, without a word", SystemCrypto.Keys == CryptoSource.Own && SystemCrypto.OwnCipher && Since(from).Count == 3);
        SystemCrypto.ForceOwn = false;
    }

    private static bool Wait(Func<bool> until, int milliseconds = 4000)
    {
        var waited = Stopwatch.StartNew();
        while (waited.ElapsedMilliseconds < milliseconds)
        {
            if (until())
                return true;
            Thread.Sleep(10);
        }

        return until();
    }

    /// <summary> Two plugins pair through a mailbox in memory, each with its own keys or the system's. Both sessions are left at the words. </summary>
    private static (PairingSession A, PairingSession B, bool Done) Pair(bool ownA, bool ownB)
    {
        var box = new MemoryMailbox();
        var a = new PairingSession(box, RandomNumberGenerator.GetBytes(32), Aria, Mira, "Mira Sol", "Twintania") { OwnKeys = ownA };
        var b = new PairingSession(box, RandomNumberGenerator.GetBytes(32), Mira, Aria, "Aria Vale", "Phoenix") { OwnKeys = ownB };
        using var stop = new CancellationTokenSource();
        var runs = new[] { a.RunAsync(stop.Token), b.RunAsync(stop.Token) };
        var done = Wait(() => a.Stage == PairingStage.Compare && b.Stage == PairingStage.Compare);
        a.Confirm();
        b.Confirm();
        stop.Cancel();
        Task.WaitAll(runs);
        return (a, b, done);
    }

    private static bool Same((PairingSession A, PairingSession B, bool Done) pair)
        => pair.Done && pair.A.Secret != null && pair.B.Secret != null && pair.A.Secret.SequenceEqual(pair.B.Secret) && pair.A.Words.Length == 3 && pair.A.Words.SequenceEqual(pair.B.Words);

    /// <summary> A setup box and a live box locked on one side and opened on the other, each side with its own lock or the system's. </summary>
    private static bool BoxesCross(byte[] secret, bool ownLocks, bool ownOpens)
    {
        var address = PairCrypto.BoxAddress(secret, Aria);
        var live = PairCrypto.LiveAddress(secret, Aria);
        var said = RandomNumberGenerator.GetBytes(200);
        SystemCrypto.ForceOwn = ownLocks;
        var sealedBox = PairCrypto.Seal(secret, Aria, address, new BoxContent(1234, Aria, "ENT1:a-setup"));
        var sealedLive = PairCrypto.SealLive(secret, Aria, live, said);
        SystemCrypto.ForceOwn = ownOpens;
        var opened = PairCrypto.TryOpen(secret, Aria, address, sealedBox, out var content) && content == new BoxContent(1234, Aria, "ENT1:a-setup");
        var openedLive = PairCrypto.TryOpenLive(secret, Aria, live, sealedLive, out var heard) && heard.AsSpan(0, 200).SequenceEqual(said);
        var bent = (byte[])sealedBox.Clone();
        bent[^3] ^= 4;
        var refused = !PairCrypto.TryOpen(secret, Aria, address, bent, out _);
        SystemCrypto.ForceOwn = false;
        return opened && openedLive && refused;
    }

    private static void WholePairings(T t)
    {
        var mixed = Pair(ownA: true, ownB: false);
        t.Check($"pairing, Entwine's own keys with Windows' own: the same secret and words ({string.Join(" ", mixed.A.Words)})",
            Same(mixed) && mixed.A.UsedOwnKeys && !mixed.B.UsedOwnKeys);
        var other = Pair(ownA: false, ownB: true);
        t.Check($"pairing, the other way round: the same ({string.Join(" ", other.A.Words)})", Same(other) && !other.A.UsedOwnKeys && other.B.UsedOwnKeys);

        SystemCrypto.ForceOwn = true;
        var both = Pair(ownA: false, ownB: false);
        SystemCrypto.ForceOwn = false;
        t.Check($"pairing, both on Entwine's own, as two Linux players: the same ({string.Join(" ", both.A.Words)})", Same(both) && both.A.UsedOwnKeys && both.B.UsedOwnKeys);

        if (Same(mixed) && Same(other) && Same(both))
        {
            t.Check("boxes: locked by Entwine's own, opened by Windows'; and a changed one refused", BoxesCross(mixed.A.Secret!, ownLocks: true, ownOpens: false));
            t.Check("boxes: locked by Windows', opened by Entwine's own", BoxesCross(other.A.Secret!, ownLocks: false, ownOpens: true));
            t.Check("boxes: both on Entwine's own", BoxesCross(both.A.Secret!, ownLocks: true, ownOpens: true));
        }

        // The keys and nonces every version has been held to since pairing came (see PairingTests): with Entwine's own key
        // on one side, the same promise, secret and words, so a Linux player pairs with every Windows version.
        var knownScalarA = Hex("3559cf303a541226d462851367d41be06699e4a98d9202ca6455f136bed842d1");
        using var knownB = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = Hex("0e548d7e9d887102f00dad25dac09428669006ce3b9698a7e0100bcbf1c2f129"),
            Q = new ECPoint { X = Hex("912baa5c1f4d1238c3f6c6b380eb4ba7ead61a97e4db309072819bfae77a947f"), Y = Hex("ad64829174fba6a414921d370f9a56b876663b655a1682bd439f7339fbdd1a18") },
        });
        using var ownA = PairKey.OfScalar(knownScalarA);
        var systemB = PairKey.Of(knownB);
        var (nonceA, nonceB) = (Hex("000102030405060708090a0b0c0d0e0f"), Hex("101112131415161718191a1b1c1d1e1f"));
        var (secret, words) = PairCrypto.Agree(ownA, ownA.PublicKey, nonceA, systemB.PublicKey, nonceB, Aria, Mira);
        var (secretB, wordsB) = PairCrypto.Agree(systemB, systemB.PublicKey, nonceB, ownA.PublicKey, nonceA, Mira, Aria);
        t.Check($"pairing: Entwine's own key gives the promise, secret and words every version has given ({string.Join(" ", words)})",
            Convert.ToHexStringLower(PairCrypto.Promise(ownA.PublicKey, nonceA)) == "ab97fb1a493a4a6174e89ce117ecff28b325784cb7169e43952dc342f9a63aa8"
            && Convert.ToHexStringLower(secret) == "f031703505117e53b79bb9a315aa7b86a85ea674c7f31344d4b9f37bc9e04ef3" && secretB.SequenceEqual(secret)
            && words.SequenceEqual(new[] { "kettle", "sunset", "pebble" }) && wordsB.SequenceEqual(words));
    }

    /// <summary> A system key that can be made and shown but not agreed with, as when the system's agreement is missing. </summary>
    private sealed class NoAgreement : ECDiffieHellman
    {
        private readonly ECDiffieHellman inner = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

        public override ECDiffieHellmanPublicKey PublicKey => inner.PublicKey;

        public override ECParameters ExportParameters(bool includePrivateParameters) => inner.ExportParameters(includePrivateParameters);

        public override void ImportParameters(ECParameters parameters) => inner.ImportParameters(parameters);

        public override void GenerateKey(ECCurve curve) => inner.GenerateKey(curve);

        public override byte[] DeriveRawSecretAgreement(ECDiffieHellmanPublicKey otherPartyPublicKey) => throw new CryptographicException(NotSupported);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }

    // NTE_NOT_SUPPORTED: what Wine's ncrypt answers when asked for an ECDH key.
    private const int NotSupported = unchecked((int)0x80090029);

    /// <summary> An attempt against a key and promise left at the meeting place, as the other side's. </summary>
    private static PairingSession Against(byte[] key, Func<MemoryMailbox, MemoryMailbox>? change = null)
    {
        var meet = PairCrypto.Meet(Aria, Mira);
        var nonce = RandomNumberGenerator.GetBytes(PairCrypto.NonceLength);
        var box = new MemoryMailbox();
        box.Plant(MailKind.Meet, meet.PromiseTheirs, PairCrypto.Promise(key, nonce));
        box.Plant(MailKind.Meet, meet.KeyTheirs, key.Concat(nonce).ToArray());
        return new PairingSession(change?.Invoke(box) ?? box, RandomNumberGenerator.GetBytes(32), Aria, Mira, "Mira Sol", "Twintania");
    }

    /// <summary> Runs an attempt until it fails by itself or reaches the words, four seconds at most. False when something escaped it. </summary>
    private static bool RunUntilDone(PairingSession session)
    {
        using var stop = new CancellationTokenSource();
        var run = session.RunAsync(stop.Token);
        Wait(() => session.Stage is PairingStage.Failed or PairingStage.Compare);
        stop.Cancel();
        try
        {
            run.Wait();
            return true;
        }
        catch (AggregateException)
        {
            return false;
        }
    }

    private static void WhenTheSystemFails(T t)
    {
        using var other = PairKey.MakeOwn();
        const string madeNoSense = "What came back from the mailbox made no sense. Press Pair again.";

        // The system cannot make a key, as Wine's ncrypt cannot: the check at the first press says so, and Entwine's own is used.
        SystemCrypto.Reset();
        PairKey.SystemMaker = () => throw new CryptographicException(NotSupported);
        var from = Mark();
        var keys = SystemCrypto.Keys;
        var said = Since(from);
        t.Check($"no key from the system: Entwine's own is used, and the log says why ({said.LastOrDefault()})",
            keys == CryptoSource.Own && said.Any(line => line.StartsWith("pairing: this computer's P-256 key exchange does not work (CryptographicException: ", StringComparison.Ordinal)
                                                         && line.Contains("(0x80090029)") && line.EndsWith("; Entwine's own is used", StringComparison.Ordinal)));
        var asLinux = Pair(ownA: false, ownB: false);
        t.Check("no key from the system: a whole pairing goes through on Entwine's own", Same(asLinux) && asLinux.A.UsedOwnKeys && asLinux.B.UsedOwnKeys);

        // The system makes keys but cannot agree: the same.
        SystemCrypto.Reset();
        PairKey.SystemMaker = () => new NoAgreement();
        from = Mark();
        keys = SystemCrypto.Keys;
        t.Check("no agreement from the system: Entwine's own is used, and the log says why",
            keys == CryptoSource.Own && Since(from).Any(line => line.Contains("P-256 key exchange does not work (CryptographicException: ") && line.Contains("(0x80090029)")));

        // The system passed its check, then fails in use when the keys are agreed: the attempt ends with the same words as
        // before for the user, the log says what failed and where, and the next attempt is on Entwine's own.
        SystemCrypto.Reset();
        PairKey.SystemMaker = null;
        _ = SystemCrypto.Keys;
        PairKey.SystemMaker = () => new NoAgreement();
        from = Mark();
        var failing = Against(other.PublicKey);
        var ended = RunUntilDone(failing);
        said = Since(from);
        t.Check("the system fails in use: the user is told what they were told before", ended && failing.Stage == PairingStage.Failed && failing.Problem == madeNoSense && !failing.UsedOwnKeys);
        t.Check($"the system fails in use: the log has the exception's type and message, and the step ({said.FirstOrDefault(line => line.Contains("went wrong"))})",
            said.Any(line => line.StartsWith("pairing: with Mira Sol it went wrong while agreeing on the secret: CryptographicException: ", StringComparison.Ordinal) && line.EndsWith("(0x80090029)", StringComparison.Ordinal)));
        t.Check("the system fails in use: the log says Entwine's own takes over",
            said.Any(line => line.StartsWith("pairing: this computer's P-256 key exchange stopped working (CryptographicException: ", StringComparison.Ordinal)) && SystemCrypto.Keys == CryptoSource.Own);
        var again = Against(other.PublicKey);
        t.Check("the system fails in use: pressing Pair again works, on Entwine's own", RunUntilDone(again) && again.Stage == PairingStage.Compare && again.UsedOwnKeys);

        // The system passed its check, then cannot make a key at the press: that attempt goes on with Entwine's own.
        SystemCrypto.Reset();
        PairKey.SystemMaker = null;
        _ = SystemCrypto.Keys;
        PairKey.SystemMaker = () => throw new CryptographicException(NotSupported);
        from = Mark();
        var switched = Against(other.PublicKey);
        t.Check("no key from the system at the press: the attempt goes on with Entwine's own",
            RunUntilDone(switched) && switched.Stage == PairingStage.Compare && switched.UsedOwnKeys && Since(from).Any(line => line.Contains("stopped working")));
        PairKey.SystemMaker = null;
        SystemCrypto.Reset();
        _ = SystemCrypto.Keys;

        // A key that is no point: the same words for the user as before, and the log says why.
        var offCurve = (byte[])other.PublicKey.Clone();
        offCurve[^1] ^= 1;
        from = Mark();
        var bad = Against(offCurve);
        t.Check("a key off the curve: the user is told what they were told before", RunUntilDone(bad) && bad.Stage == PairingStage.Failed && bad.Problem == madeNoSense);
        t.Check("a key off the curve: the log says so",
            Since(from).Any(line => line == "pairing: with Mira Sol it went wrong while agreeing on the secret: CryptographicException: The point of this key is not on the curve. (0x80131501)"));

        // Something nobody thought of: the same words as before for the user, and the log has the rest.
        from = Mark();
        var odd = Against(other.PublicKey, box =>
        {
            box.OnRead = (_, _, _) => throw new InvalidOperationException("Something odd.");
            return box;
        });
        t.Check("something unexpected: the user is told what they were told before",
            RunUntilDone(odd) && odd.Stage == PairingStage.Failed && odd.Problem == "Something unexpected went wrong (InvalidOperationException). Press Pair again.");
        t.Check("something unexpected: the log has its type, message and step",
            Since(from).Any(line => line == "pairing: with Mira Sol it went wrong while waiting for their promise: InvalidOperationException: Something odd. (0x80131509)"));

        // Nothing in any of it is a key's point or a secret.
        var all = Since(0);
        var secretHex = new[] { other.PublicKey[27..], asLinux.A.Secret ?? [] }.Select(Convert.ToHexString).ToArray();
        t.Check($"the log: {all.Count} lines from these checks, none with a key or a secret in it",
            all.Count > 0 && all.All(line => secretHex.All(hex => hex.Length == 0 || !line.Contains(hex[..16], StringComparison.OrdinalIgnoreCase))));
    }
}
