using System.Text.RegularExpressions;

namespace SpeakUp.Ai;

// Diacritics for the audio only; the text on screen stays as written. The Arabic voices guess the vowels of bare
// text and often guess wrong ("عملت" read as "عَمِلَتْ" rather than "عَمِلْتَ"). Only words whose reading is settled in
// an interview question are listed, so ambiguous ones such as من, أن or عمل are left for the voice to decide.
// The local models were tried for this and rewrote the words themselves.
internal static partial class ArabicSpeechTashkeel
{
    private const string Words = """
        حَدِّثْنا حَدِّثْني صِفْ اُذْكُرْ اِشْرَحْ اِخْتَرْ أَعْطِ عَرِّفْ وَاشْرَحْ وَارْبِطْهُ
        عَمِلْتَ قُمْتَ كُنْتَ اِسْتَخْدَمْتَ نَفَّذْتَ طَوَّرْتَ وَاجَهْتَ تَعَامَلْتَ حَدَّدْتَ اِكْتَشَفْتَ أَصْلَحْتَ صَمَّمْتَ كَتَبْتَ ذَكَرْتَ
        بَنَيْتَ قَرَّرْتَ حَلَلْتَ اِخْتَبَرْتَ تَأَكَّدْتَ شَارَكْتَ سَاهَمْتَ تَعَلَّمْتَ أَضَفْتَ حَسَّنْتَ اِخْتَرْتَ تَابَعْتَ اِحْتَجْتَ
        تَحَمَّلْتَ سَاعَدْتَ شَرَحْتَ تَأَقْلَمْتَ رَتَّبْتَ اِسْتَلَمْتَ جَرَّبْتَ حَافَظْتَ قَبِلْتَ لَاحَظْتَ قِسْتَ بَادَرْتَ أَحْدَثْتَ
        طَبَّقْتَ قَدَّمْتَ عَرَضْتَ دَعَمْتَ فَسَّرْتَ أَدَرْتَ قُدْتَ وَأَبْلَغْتَ اِخْتَلَفْتَ اِضْطُرِرْتَ فَعَلْتَ أَصْبَحْتَ
        تَلَقَّيْتَها تَعَلَّمْتَهُ اِرْتَكَبْتَهُ اِتَّخَذْتَهُ وَاجَهْتَهُ حَلَلْتَها أَصْلَحْتَهُ وَضَعْتَهُ اِسْتَخْدَمْتَهُ قَدَّمْتَهُ عَرَضْتَهُ لَاحَظْتَها
        تَعَلُّمَهُ جَذَبَكَ خِبْرَتكَ حَمَاسكَ عَمَلكَ بَيْنكَ أَوْلَوِيَّاتكَ مِنْكَ عَنْكَ لَكَ لَدَيْكَ مَجَالكَ تَطَوُّركَ لِنَفْسكَ تَقَدُّمكَ
        فَرِيقكَ هُدُوئكَ سَيْطَرَتكَ سِيرَتكَ مَهَمَّتكَ لِخُطُواتكَ قُدْرَتكَ نَفْسكَ أَهْدَافكَ دَوْركَ مُسَاهَمَتكَ تَخَصُّصكَ أَسَابِيعكَ خُطَّتكَ
        خُطُواتكَ نَظَركَ مَهَامّكَ تَوَقُّعَاتكَ نَجَاحكَ مَشْرُوعكَ تَجْرِبَتكَ إِجَابَتكَ دِرَاسَتكَ تَدْرِيبكَ
        تَتَعَامَلُ تَبْدَأُ تَوَدُّ يُمْكِنُكَ تَسْتَخْدِمُها تَفَضِّلُ تَتَحَقَّقُ تَأَقْلَمُ تُخَطِّطُ تُقَيِّمُ تُرِيدُ تَعْمَلُ تَتَصَرَّفُ تَكْتَشِفُ
        تَخْتَارُ تَبْحَثُ تَسْتَعِدُّ تُوَازِنُ تُوَثِّقُ تُرَتِّبُ تُقَسِّمُ تَحْمِي تُقَرِّرُ تَخْتَبِرُ تُرَاقِبُها تَجْعَلُ تُرَاجِعُ تَمْنَعُ تَشْرَحُ تَحْتَاجُ
        تُثْبِتُ تَطْمَحُ تَفْتَخِرُ تَرْغَبُ سَتَتَّخِذُها سَتَتَعَرَّفُ سَتُنَاقِشُ يُنَاسِبُهُ يُحَافِظُ يُسَاعِدُكَ تُؤَهِّلُكَ
        كَيْفَ وَكَيْفَ فَكَيْفَ أَيْنَ وَأَيْنَ مَتى مَاذا وَماذا لِماذا وَلِماذا الَّذِي الَّتِي عِنْدَما إِذا
        تَغَيَّرَتْ الدَّوْر الْفَرِيق الْمَهَمَّة مَهَمَّة الْأُولَى مُشْكِلَة التِّقْنِيّ تِقْنِيّ مَسْؤُولِيَّة الْمَسْؤُولِيَّة مَرَّة صَعْبَة مِيزَة
        أَدَاة الْإِعْلَان الْحَلّ الْمِهَنِيَّة الْبَيَانَات الْوَظِيفَة الْمُقَابَلَة السُّؤَال النَّتِيجَة التَّغْيِير
        """;

    private static readonly Dictionary<string, string> Spoken = Words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .ToDictionary(word => Marks().Replace(word, ""), StringComparer.Ordinal);

    public static string Apply(string text) => ArabicWord().Replace(text, match =>
    {
        var bare = Marks().Replace(match.Value, "");
        if (Spoken.TryGetValue(bare, out var word)) return word;
        // "and" or "so" written onto a listed word.
        return bare.Length > 3 && bare[0] is 'و' or 'ف' && Spoken.TryGetValue(bare[1..], out word)
            ? bare[0] + "\u064E" + word : match.Value;
    });

    [GeneratedRegex(@"[\u0621-\u0652\u0670]+")]
    private static partial Regex ArabicWord();

    [GeneratedRegex(@"[\u064B-\u0652\u0670]")]
    private static partial Regex Marks();
}
