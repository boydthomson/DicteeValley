// Usage: SpeechList <words folder> <conjugations.json>
// Runs the same generators as the mod and the web app over every week file and prints each distinct answer.
using DicteeValley.Core.Conjugation;
using DicteeValley.Core.Language;
using DicteeValley.Core.Parsing;
using DicteeValley.Core.Questions;

string wordsDir = args[0];
LanguagePack language = LanguagePack.Default;
ConjugationTable table = ConjugationTable.Parse(File.ReadAllText(args[1]), null, language);
IQuestionGenerator[] generators =
{
    new ConjugationQuestionGenerator(table, null, language),
    new PluralQuestionGenerator(null, language),
    new LookCoverWriteQuestionGenerator(null, language)
};

var answers = new SortedSet<string>(StringComparer.Ordinal);
foreach (string path in Directory.GetFiles(wordsDir, "*.txt"))
{
    string text = TextDecoder.Decode(File.ReadAllBytes(path), out _);
    var week = WordListParser.Parse(text, new ParseOptions { Language = language });
    foreach (IQuestionGenerator generator in generators)
        foreach (Question question in generator.Generate(week))
            answers.Add(question.Answer.Normalize());
}
Console.OutputEncoding = System.Text.Encoding.UTF8;
foreach (string answer in answers)
    Console.WriteLine(answer);
