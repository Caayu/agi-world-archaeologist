using System.Text.Json;

namespace WorldArchaeologist.Normalization;

public sealed record SemanticClassification(
    string Family,
    string Subfamily,
    string? ModularKitFamily,
    string? ModularPieceRole,
    string RuleId,
    double Confidence
);

public sealed class ClassificationOverrides
{
    public Dictionary<string, ObjectOverrideEntry> ObjectFamilyOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> InteriorCategoryOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> BuildingPurposeOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ObjectOverrideEntry
{
    public string Family { get; set; } = "";
    public string Subfamily { get; set; } = "";
    public string? Note { get; set; }
}

public sealed class SemanticClassifier
{
    private readonly ClassificationOverrides _overrides;

    public SemanticClassifier(string? overridesPath = null)
    {
        _overrides = new ClassificationOverrides();
        if (!string.IsNullOrWhiteSpace(overridesPath) && File.Exists(overridesPath))
        {
            try
            {
                var doc = JsonSerializer.Deserialize<ClassificationOverrides>(
                    File.ReadAllText(overridesPath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (doc != null)
                {
                    _overrides.ObjectFamilyOverrides = new Dictionary<string, ObjectOverrideEntry>(doc.ObjectFamilyOverrides, StringComparer.OrdinalIgnoreCase);
                    _overrides.InteriorCategoryOverrides = new Dictionary<string, string>(doc.InteriorCategoryOverrides, StringComparer.OrdinalIgnoreCase);
                    _overrides.BuildingPurposeOverrides = new Dictionary<string, string>(doc.BuildingPurposeOverrides, StringComparer.OrdinalIgnoreCase);
                }
            }
            catch
            {
                // Ignore malformed optional override file; defaults remain deterministic.
            }
        }
    }

    public SemanticClassification ClassifyObject(
        string formKey,
        string recordType,
        string? editorId,
        string? modelPath,
        string keywordsCsv,
        string? subTypeTag,
        bool isQuestItem)
    {
        if (_overrides.ObjectFamilyOverrides.TryGetValue(formKey, out var ov))
            return new SemanticClassification(ov.Family, ov.Subfamily, null, null, "MANUAL_OVERRIDE", 1.0);

        var ed = (editorId ?? "").ToLowerInvariant();
        var mp = (modelPath ?? "").ToLowerInvariant();
        var kw = (keywordsCsv ?? "").ToLowerInvariant();
        var st = (subTypeTag ?? "").ToLowerInvariant();

        var (kitFamily, pieceRole) = ExtractModularKitAndRole(mp, ed);

        // Invisible / engine markers first so they never contaminate physical prop counts
        if (mp.Contains("\\markers\\") || ed.StartsWith("xmarker") || ed.Contains("roommarker") ||
            ed.Contains("portalmarker") || ed.Contains("collisionmarker") || ed.Contains("audiomarker") ||
            ed.Contains("lightbox") || ed.StartsWith("fx") && mp.Contains("\\effects\\"))
        {
            return new SemanticClassification("Marcadores técnicos", "EngineMarker", null, null, "SIG_MARKER_PATH_OR_EDID", 0.99);
        }

        switch (recordType)
        {
            case "WEAP":
                if (ed.Contains("pickaxe") || ed.Contains("woodcutter") || kw.Contains("weaptypepickaxe"))
                    return new SemanticClassification("Ferramentas", "Ferramenta portátil", null, null, "REC_WEAP_TOOL", 0.98);
                if (st.Contains("staff") || kw.Contains("weaptypestaff"))
                    return new SemanticClassification("Objetos mágicos", "Cajado arcano", null, null, "REC_WEAP_STAFF", 0.96);
                return new SemanticClassification("Armas", string.IsNullOrEmpty(subTypeTag) ? "Arma" : subTypeTag, null, null, "REC_WEAP", 0.99);

            case "AMMO":
                return new SemanticClassification("Armas", "Munição", null, null, "REC_AMMO", 0.99);

            case "ARMO":
                if (kw.Contains("armorclothing") || kw.Contains("clothing") || st == "clothing" || st == "jewelry")
                    return new SemanticClassification("Vestuário", st == "jewelry" ? "Joalheria" : "Roupa civil/mago", null, null, "REC_ARMO_CLOTHING", 0.98);
                return new SemanticClassification("Armaduras", string.IsNullOrEmpty(subTypeTag) ? "Armadura" : subTypeTag, null, null, "REC_ARMO_ARMOR", 0.99);

            case "ARMA":
                return new SemanticClassification("Armaduras", "Malha vestível (ARMA)", null, null, "REC_ARMA", 0.99);

            case "INGR":
                return new SemanticClassification("Ingredientes", "Ingrediente alquímico", null, null, "REC_INGR", 1.0);

            case "ALCH":
                if (st == "drink" || kw.Contains("vendoritemfood") && (ed.Contains("ale") || ed.Contains("mead") || ed.Contains("wine") || ed.Contains("milk") || ed.Contains("drink") || mp.Contains("wine") || mp.Contains("mead") || mp.Contains("mug")))
                    return new SemanticClassification("Bebidas", "Bebida consumível", null, null, "REC_ALCH_DRINK", 0.95);
                if (st == "food" || kw.Contains("vendoritemfood") || kw.Contains("food") || mp.Contains("\\food"))
                    return new SemanticClassification("Alimentos", "Alimento consumível", null, null, "REC_ALCH_FOOD", 0.97);
                return new SemanticClassification("Objetos mágicos", st == "poison" ? "Veneno alquímico" : "Poção alquímica", null, null, "REC_ALCH_POTION", 0.96);

            case "BOOK":
                if (st == "spelltome" || ed.StartsWith("spelltome") || kw.Contains("vendoritemspelltome"))
                    return new SemanticClassification("Objetos mágicos", "Tomo de magia", null, null, "REC_BOOK_SPELLTOME", 0.99);
                if (st == "blackbook" || isQuestItem || ed.Contains("journal") || ed.Contains("note") || ed.Contains("letter"))
                    return new SemanticClassification("Objetos narrativos", st == "blackbook" ? "Black Book" : "Nota/Diário", null, null, "REC_BOOK_NARRATIVE", 0.92);
                return new SemanticClassification("Livros e objetos culturais", string.IsNullOrEmpty(subTypeTag) ? "Livro" : subTypeTag, null, null, "REC_BOOK", 0.98);

            case "LIGH":
                return new SemanticClassification("Iluminação", ed.Contains("torch") ? "Tocha portátil" : "Fonte luminosa", null, null, "REC_LIGH", 1.0);

            case "TREE":
                return new SemanticClassification("Vegetação", ClassifyTreeSpecies(ed, mp), null, null, "REC_TREE", 1.0);

            case "GRAS":
                return new SemanticClassification("Vegetação", "Grama procedural", null, null, "REC_GRAS", 1.0);

            case "FLOR":
                if (ed.Contains("coinpurse") || mp.Contains("coinpurse"))
                    return new SemanticClassification("Economia", "Bolsa de moedas", null, null, "REC_FLOR_COINPURSE", 0.95);
                if (ed.Contains("clam") || ed.Contains("nest") || ed.Contains("beehive") || ed.Contains("salmon") || ed.Contains("hanging"))
                    return new SemanticClassification("Recursos naturais", "Recurso biológico coletável", null, null, "REC_FLOR_FAUNA_RES", 0.93);
                return new SemanticClassification("Vegetação", "Flora coletável", null, null, "REC_FLOR", 0.97);

            case "FURN":
                if (kw.Contains("wicrafting") || kw.Contains("crafting") || ed.Contains("forge") || ed.Contains("smelter") ||
                    ed.Contains("tanning") || ed.Contains("workbench") || ed.Contains("grindstone") || ed.Contains("alchemy") ||
                    ed.Contains("enchanter") || ed.Contains("cooking") || ed.Contains("woodchop") || ed.Contains("grainmill") ||
                    ed.Contains("sawmill") || ed.Contains("oven") || ed.Contains("churn"))
                {
                    return new SemanticClassification("Estações de produção", ClassifyCraftingStation(ed, kw), null, null, "REC_FURN_CRAFTING", 0.99);
                }
                return new SemanticClassification("Mobiliário", ClassifyFurnitureSubfamily(ed, mp), null, null, "REC_FURN", 0.97);

            case "CONT":
                if (ed.Contains("barrel") || ed.Contains("crate") || mp.Contains("barrel") || mp.Contains("crate"))
                    return new SemanticClassification("Infraestrutura", "Armazenamento/Carga", null, null, "REC_CONT_CARGO", 0.90);
                return new SemanticClassification("Mobiliário", "Contêiner/Mobiliário", null, null, "REC_CONT", 0.94);

            case "DOOR":
                return new SemanticClassification("Infraestrutura", "Porta", kitFamily, "Porta", "REC_DOOR", 0.98);

            case "ACTI":
                if (ed.Contains("mineore") || mp.Contains("mineore") || ed.Contains("quarrystone") || ed.Contains("minestone") || ed.Contains("claydeposit") || ed.Contains("mineclay"))
                    return new SemanticClassification("Recursos naturais", ClassifyMineralVein(ed, mp), null, null, "REC_ACTI_MINERAL", 0.99);
                if (ed.Contains("shrine") || ed.Contains("wordwall") || ed.Contains("doomstone") || ed.Contains("standingstone"))
                    return new SemanticClassification("Objetos mágicos", "Altar/Monumento ativo", null, null, "REC_ACTI_SACRED", 0.95);
                if (ed.Contains("lever") || ed.Contains("chain") || ed.Contains("button") || ed.Contains("trap") || ed.Contains("gate") || ed.Contains("bridge"))
                    return new SemanticClassification("Infraestrutura", "Mecanismo/Infraestrutura", kitFamily, pieceRole, "REC_ACTI_MECH", 0.90);
                return new SemanticClassification("Objetos narrativos", "Ativador interativo", kitFamily, pieceRole, "REC_ACTI_OTHER", 0.80);

            case "MISC":
                if (ed == "gold001")
                    return new SemanticClassification("Economia", "Moeda", null, null, "REC_MISC_CURRENCY", 1.0);
                if (ed.StartsWith("bonehuman"))
                    return new SemanticClassification("Restos biológicos", "Osso humano", null, null, "REC_MISC_BONE", 0.98);
                if (ed.StartsWith("ruinedbook"))
                    return new SemanticClassification("Livros e objetos culturais", "Livro arruinado", null, null, "REC_MISC_RUINED_BOOK", 0.98);
                if (isQuestItem || ed.Contains("claw") || kw.Contains("vendoritemdaedricartifact") || ed.Contains("paragongem") || ed.Contains("barenziah"))
                    return new SemanticClassification("Objetos narrativos", "Item narrativo/chave", null, null, "REC_MISC_NARRATIVE", 0.94);
                if (kw.Contains("vendoritemsoulgem") || ed.Contains("soulgem"))
                    return new SemanticClassification("Objetos mágicos", "Soul Gem", null, null, "REC_MISC_SOULGEM", 0.99);
                if (kw.Contains("vendoritemoreingot") || ed.Contains("ingot") || ed.StartsWith("ore") || kw.Contains("vendoritemanimalhide") || ed.Contains("pelt") || ed.Contains("leather") || ed.Contains("firewood"))
                    return new SemanticClassification("Recursos naturais", "Matéria-prima/Insumo", null, null, "REC_MISC_RAW", 0.96);
                if (kw.Contains("vendoritemtool") || ed.Contains("hammer") || ed.Contains("tongs") || ed.Contains("bellows") || ed.Contains("shovel") || ed.Contains("broom") || ed.Contains("embalming") || ed.Contains("saw") || ed.Contains("scissors") || ed.Contains("knife01"))
                    return new SemanticClassification("Ferramentas", "Ferramenta/Utensílio laboral", null, null, "REC_MISC_TOOL", 0.94);
                if (ed.Contains("lute") || ed.Contains("flute") || ed.Contains("drum") || ed.Contains("statue"))
                    return new SemanticClassification("Livros e objetos culturais", "Instrumento/Artefato cultural", null, null, "REC_MISC_CULTURAL", 0.95);
                return new SemanticClassification("Objetos domésticos", ClassifyDomesticClutter(ed, mp), null, null, "REC_MISC_CLUTTER", 0.93);

            case "STAT":
            case "MSTT":
                if (mp.Contains("\\architecture\\") || mp.Contains("\\dungeons\\"))
                {
                    if (ed.Contains("bridge") || ed.Contains("road") || ed.Contains("fence") || ed.Contains("wall") && mp.Contains("road") || ed.Contains("dock") || ed.Contains("pier"))
                        return new SemanticClassification("Infraestrutura", "Via/Ponte/Cerca/Doca", kitFamily, pieceRole, "STAT_PATH_INFRA", 0.90);
                    if (ed.Contains("banner") || ed.Contains("statue") || ed.Contains("shrine") || ed.Contains("wordwall"))
                        return new SemanticClassification("Livros e objetos culturais", "Monumento/Estandarte", kitFamily, "Decorativa", "STAT_CULTURAL", 0.90);
                    return new SemanticClassification("Arquitetura", kitFamily ?? "Estrutura modular", kitFamily, pieceRole, "STAT_PATH_ARCH", 0.95);
                }
                if (mp.Contains("\\landscape\\"))
                {
                    if (mp.Contains("tree") || mp.Contains("plant") || mp.Contains("shrub") || mp.Contains("bush") || mp.Contains("kelp") || mp.Contains("vine") || mp.Contains("fern") || mp.Contains("moss"))
                        return new SemanticClassification("Vegetação", "Vegetação estática", null, null, "STAT_LAND_VEG", 0.93);
                    if (mp.Contains("road") || mp.Contains("bridge"))
                        return new SemanticClassification("Infraestrutura", "Estrada pavimentada/Ponte", null, null, "STAT_LAND_ROAD", 0.95);
                    return new SemanticClassification("Recursos naturais", "Geologia/Rocha/Falésia", null, null, "STAT_LAND_ROCK", 0.95);
                }
                if (mp.Contains("\\furniture\\"))
                    return new SemanticClassification("Mobiliário", ClassifyFurnitureSubfamily(ed, mp), null, null, "STAT_PATH_FURN", 0.92);
                if (mp.Contains("\\clutter\\"))
                {
                    if (mp.Contains("candle") || mp.Contains("chandelier") || mp.Contains("brazier") || mp.Contains("lantern") || mp.Contains(" sconce") || ed.Contains("brazier") || ed.Contains("candle"))
                        return new SemanticClassification("Iluminação", "Luminária física/Emissor", null, null, "STAT_CLUTTER_LIGHT", 0.93);
                    if (mp.Contains("sign") || mp.Contains("cart") || mp.Contains("barrel") || mp.Contains("crate") || mp.Contains("woodpile") || mp.Contains("well"))
                        return new SemanticClassification("Infraestrutura", "Infraestrutura cotidiana", null, null, "STAT_CLUTTER_INFRA", 0.89);
                    if (mp.Contains("statue") || mp.Contains("banner") || mp.Contains("rug") || mp.Contains("tapestry") || mp.Contains("painting") || mp.Contains("plaque"))
                        return new SemanticClassification("Decoração", "Tapeçaria/Decoração", null, null, "STAT_CLUTTER_DECOR", 0.91);
                    return new SemanticClassification("Decoração", "Clutter estático", null, null, "STAT_CLUTTER_GEN", 0.85);
                }
                return new SemanticClassification("Decoração", "Estático geral", kitFamily, pieceRole, "STAT_FALLBACK", 0.70);

            case "SPEL":
            case "ENCH":
            case "SHOU":
                return new SemanticClassification("Objetos mágicos", recordType, null, null, $"REC_{recordType}", 1.0);

            default:
                return new SemanticClassification("Metadados de sistema", recordType, null, null, "REC_SYSTEM", 0.95);
        }
    }

    public static (string? KitFamily, string? PieceRole) ExtractModularKitAndRole(string mp, string ed)
    {
        if (string.IsNullOrEmpty(mp)) return (null, null);
        if (!mp.Contains("\\architecture\\") && !mp.Contains("\\dungeons\\"))
            return (null, null);

        var parts = mp.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        string? kit = parts.Length >= 3 ? parts[2] : null;
        var file = Path.GetFileNameWithoutExtension(mp);

        string role = "Estrutural";
        if (file.Contains("wall") || ed.Contains("wall")) role = "Parede";
        else if (file.Contains("floor") || file.Contains("ground") || ed.Contains("floor")) role = "Piso";
        else if (file.Contains("ceil") || file.Contains("roof") || ed.Contains("roof")) role = "Teto/Telhado";
        else if (file.Contains("stair") || file.Contains("step") || file.Contains("ramp")) role = "Escada/Rampa";
        else if (file.Contains("pillar") || file.Contains("column") || file.Contains("post")) role = "Coluna";
        else if (file.Contains("door")) role = "Porta";
        else if (file.Contains("arch")) role = "Arco";
        else if (file.Contains("hall") || file.Contains("corridor") || file.Contains("pass")) role = "Corredor";
        else if (file.Contains("trans") || file.Contains("join") || file.Contains("cap") || file.Contains("plug") || file.Contains("trim") || file.Contains("detwist")) role = "Transição/Glue";
        else if (file.Contains("plat") || file.Contains("balc") || file.Contains("walkway") || file.Contains("scaff") || file.Contains("ledge")) role = "Plataforma";
        else if (file.Contains("base") || file.Contains("found")) role = "Fundação";
        else if (mp.Contains("\\caves\\") || file.Contains("cave") || file.Contains("rock")) role = "Casca Orgânica";
        else if (file.Contains("clutter") || file.Contains("decor") || file.Contains("orn") || file.Contains("banner")) role = "Decorativa";

        return (kit, role);
    }

    private static string ClassifyTreeSpecies(string ed, string mp)
    {
        var s = ed + " " + mp;
        if (s.Contains("aspen")) return "Álamo (Aspen)";
        if (s.Contains("reach")) return "Árvore do Reach";
        if (s.Contains("juniper")) return "Zimbro (Juniper)";
        if (s.Contains("dead") || s.Contains("charred") || s.Contains("stump") || s.Contains("fallen")) return "Pinheiro morto / Tronco";
        if (s.Contains("pine") || s.Contains("forest")) return "Pinheiro (Pine)";
        if (s.Contains("tundra") || s.Contains("shrub") || s.Contains("fern") || s.Contains("bush") || s.Contains("vine") || s.Contains("kelp")) return "Arbusto / Rasteira (TREE)";
        return "Outra espécie (TREE)";
    }

    private static string ClassifyMineralVein(string ed, string mp)
    {
        var s = ed + " " + mp;
        if (s.Contains("quarry") || s.Contains("minestone")) return "Pedreira (Quarry Stone)";
        if (s.Contains("clay")) return "Jazida de Argila (Clay)";
        if (s.Contains("iron")) return "Veio de Ferro";
        if (s.Contains("corundum")) return "Veio de Corundum";
        if (s.Contains("quicksilver")) return "Veio de Quicksilver";
        if (s.Contains("silver")) return "Veio de Prata";
        if (s.Contains("orichalcum")) return "Veio de Orichalcum";
        if (s.Contains("gold")) return "Veio de Ouro";
        if (s.Contains("moonstone")) return "Veio de Moonstone";
        if (s.Contains("ebony")) return "Veio de Ébano";
        if (s.Contains("malachite")) return "Veio de Malaquita";
        if (s.Contains("stalhrim")) return "Veio de Stalhrim";
        if (s.Contains("geode")) return "Geodo de Soul Gem";
        return "Veio mineral (Outro)";
    }

    private static string ClassifyCraftingStation(string ed, string kw)
    {
        var s = ed + " " + kw;
        if (s.Contains("smelter")) return "Fundição (Smelter)";
        if (s.Contains("forge") || s.Contains("anvil")) return "Forja/Bigorna (Forge)";
        if (s.Contains("tanning")) return "Curtume (Tanning Rack)";
        if (s.Contains("workbench")) return "Bancada de Armadura (Workbench)";
        if (s.Contains("grindstone")) return "Pedra de Amolar (Grindstone)";
        if (s.Contains("alchemy")) return "Laboratório Alquímico";
        if (s.Contains("enchant")) return "Encantador Arcano";
        if (s.Contains("cook") || s.Contains("spit") || s.Contains("oven")) return "Cozinha/Caldeirão/Forno";
        if (s.Contains("grainmill")) return "Moinho de Grãos";
        if (s.Contains("sawmill") || s.Contains("woodmill")) return "Serraria (Sawmill)";
        if (s.Contains("woodchop")) return "Cepo de Lenha";
        return "Estação de Produção";
    }

    private static string ClassifyFurnitureSubfamily(string ed, string mp)
    {
        var s = ed + " " + mp;
        if (s.Contains("bed") || s.Contains("bedroll") || s.Contains("hammock")) return "Cama/Leito";
        if (s.Contains("chair") || s.Contains("bench") || s.Contains("stool") || s.Contains("throne")) return "Assento";
        if (s.Contains("table") || s.Contains("counter") || s.Contains("bar") || s.Contains("desk")) return "Mesa/Balcão";
        if (s.Contains("shelf") || s.Contains("bookcase")) return "Estante";
        if (s.Contains("dresser") || s.Contains("wardrobe") || s.Contains("cupboard") || s.Contains("cabinet")) return "Armário/Cômoda";
        if (s.Contains("weaponrack") || s.Contains("plaque") || s.Contains("displaycase") || s.Contains("mannequin")) return "Expositor";
        return "Marcador/Mobiliário Geral";
    }

    private static string ClassifyDomesticClutter(string ed, string mp)
    {
        var s = ed + " " + mp;
        if (s.Contains("tankard") || s.Contains("mug") || s.Contains("cup") || s.Contains("goblet")) return "Caneca/Copo";
        if (s.Contains("plate") || s.Contains("platter") || s.Contains("bowl")) return "Prato/Tigela";
        if (s.Contains("pot") || s.Contains("kettle") || s.Contains("pan") || s.Contains("jug") || s.Contains("pitcher")) return "Panela/Jarra";
        if (s.Contains("bottle") || s.Contains("flagon")) return "Garrafa";
        if (s.Contains("basket") || s.Contains("bucket")) return "Cesto/Balde";
        if (s.Contains("candle") || s.Contains("lantern") || s.Contains("candlestick")) return "Castiçal/Lanterna";
        if (s.Contains("fork") || s.Contains("knife") || s.Contains("spoon")) return "Talher";
        return "Utensílio Doméstico";
    }

    public string ClassifyInteriorCategory(string? editorId, string locationKeywordsCsv, bool isPublic)
    {
        if (!string.IsNullOrEmpty(editorId) && _overrides.InteriorCategoryOverrides.TryGetValue(editorId, out var ov))
            return ov;

        var ed = (editorId ?? "").ToLowerInvariant();
        var kw = (locationKeywordsCsv ?? "").ToLowerInvariant();

        if (kw.Contains("loctypeinn") || ed.Contains("inn") || ed.Contains("tavern") || ed.Contains("banneredmare") || ed.Contains("beeandbarb") || ed.Contains("winking") || ed.Contains("candlehearth") || ed.Contains("silverbloodinn") || ed.Contains("deadmansdrink") || ed.Contains("moorside") || ed.Contains("frozenhearth") || ed.Contains("sleepinggiant"))
            return "Tavernas";
        if (ed.Contains("blacksmith") || ed.Contains("warmaidens") || kw.Contains("loctypeblacksmith") || ed.Contains("smith"))
            return "Ferreiros";
        if (ed.Contains("alchemy") || ed.Contains("apothecar") || ed.Contains("arcadias") || ed.Contains("hagscure") || ed.Contains("angeline") || ed.Contains("whitephial") || ed.Contains("elgrim") || ed.Contains("graveconcoctions") || ed.Contains("mortarandpestle"))
            return "Laboratórios alquímicos";
        if (kw.Contains("loctypestore") || ed.Contains("generalgoods") || ed.Contains("pawnedprawn") || ed.Contains("belethor") || ed.Contains("bitsandpieces") || ed.Contains("sadri") || ed.Contains("arnleif") || ed.Contains("graypine") || ed.Contains("riverwoodtrader") || ed.Contains("birnas"))
            return "Lojas";
        if (kw.Contains("loctypetemple") || ed.Contains("temple") || ed.Contains("hallofthedead"))
            return "Templos";
        if (ed.Contains("arcanaeum") || ed.Contains("library"))
            return "Bibliotecas";
        if (kw.Contains("loctypecastle") || ed.Contains("palace") || ed.Contains("dragonsreach") || ed.Contains("mistveilkeep") || ed.Contains("understonekeep") || ed.Contains("longhouse") || ed.Contains("highmoonhall") || ed.Contains("whitehall"))
            return "Castelos";
        if (kw.Contains("loctypebarracks") || ed.Contains("barracks") || ed.Contains("guardhouse") || ed.Contains("castledour") || ed.Contains("jorrvaskr"))
            return "Quartéis";
        if (ed.Contains("manor") || ed.Contains("hjerim") || ed.Contains("vlindrel") || ed.Contains("clan") && ed.Contains("house") || ed.Contains("erikur") || ed.Contains("vittoria") || ed.Contains("blackbriarmanor"))
            return "Mansões";
        if (ed.Contains("shack") || ed.Contains("cabin") || ed.Contains("hovel"))
            return "Cabanas";
        if (ed.Contains("barn") || ed.Contains("mill") || ed.Contains("stable") || ed.Contains("farm"))
            return "Celeiros";
        if (kw.Contains("loctypemine") || ed.Contains("mine"))
            return "Minas";
        if (kw.Contains("loctypedraugrcrypt") || ed.Contains("barrow") || ed.Contains("crypt") || ed.Contains("tomb") || ed.Contains("catacomb"))
            return "Criptas";
        if (kw.Contains("loctypedwarven") || ed.Contains("mzinchaleft") || ed.Contains("alftand") || ed.Contains("raldbthar") || ed.Contains("nchuandzel") || ed.Contains("avanchzel") || ed.Contains("bthardamz"))
            return "Ruínas Dwemer";
        if (ed.Contains("fort") || ed.Contains("keep") || ed.Contains("watchtower") || kw.Contains("loctypebanditcamp") && ed.Contains("tower"))
            return "Fortalezas";
        if (kw.Contains("loctypedungeon") || ed.Contains("cave") || ed.Contains("cavern") || ed.Contains("grotto") || ed.Contains("lair") || ed.Contains("den") || ed.Contains("pass"))
            return "Cavernas";
        if (kw.Contains("loctypedwelling") || kw.Contains("loctypeplayerhouse") || ed.Contains("house") || ed.Contains("breezehome") || ed.Contains("honeyside"))
            return "Casas comuns";

        return isPublic ? "Espaço público/Outro" : "Interior geral";
    }

    public static (string Sector, string Profession) ClassifyNpcProfession(
        string? editorId,
        string? classEditorId,
        string? raceEditorId,
        bool isChild,
        IEnumerable<string> factionEditorIds)
    {
        if (isChild || (raceEditorId ?? "").Contains("Child", StringComparison.OrdinalIgnoreCase))
            return ("Dependente/Familiar", "Criança");

        var cl = (classEditorId ?? "").ToLowerInvariant();
        var ed = (editorId ?? "").ToLowerInvariant();
        var facs = string.Join(" ", factionEditorIds).ToLowerInvariant();

        if (facs.Contains("bandit") || facs.Contains("forsworn") || facs.Contains("warlock") || facs.Contains("vampire") && ed.Contains("thrall") || ed.StartsWith("encbandit") || ed.StartsWith("encforsworn"))
            return ("Marginal/Hostil", "Bandido/Inimigo");
        if (facs.Contains("guard") || ed.Contains("guard") || cl.Contains("guard") || facs.Contains("imperial") && cl.Contains("soldier") || facs.Contains("sons") && cl.Contains("soldier"))
            return ("Militar/Segurança", "Guarda/Soldado");
        if (ed.Contains("jarl") || facs.Contains("govruling") || cl.Contains("noble") || facs.Contains("jarl") || ed.Contains("steward") || ed.Contains("housecarl"))
            return ("Institucional/Governo", "Nobre/Governante/Corte");
        if (facs.Contains("jobblacksmith") || cl.Contains("blacksmith") || cl.Contains("smith"))
            return ("Artesão", "Ferreiro");
        if (facs.Contains("jobapothecary") || cl.Contains("apothecary"))
            return ("Artesão", "Alquimista");
        if (facs.Contains("jobinnkeeper") || facs.Contains("jobbarkeeper") || cl.Contains("pawnbroker") && facs.Contains("inn") || cl.Contains("publican"))
            return ("Serviço/Comércio", "Estalajadeiro/Taberneiro");
        if (facs.Contains("jobmerchant") || facs.Contains("jobmisc") || facs.Contains("jobspell") || facs.Contains("jobjeweler") || facs.Contains("jobtailor") || facs.Contains("jobfletcher") || cl.Contains("vendor") || cl.Contains("pawnbroker"))
            return ("Serviço/Comércio", "Comerciante");
        if (facs.Contains("jobfarmer") || facs.Contains("jobminer") || facs.Contains("joblumber") || facs.Contains("jobhostler") || cl.Contains("farmer") || cl.Contains("miner") || cl.Contains("lumberjack") || cl.Contains("fisherman") || ed.Contains("hunter"))
            return ("Produtor Primário", cl.Contains("miner") || facs.Contains("miner") ? "Minerador" : (cl.Contains("lumber") || facs.Contains("lumber") ? "Lenhador" : "Agricultor/Caçador/Pescador"));
        if (facs.Contains("priest") || cl.Contains("priest") || cl.Contains("monk") || facs.Contains("greybeard") || facs.Contains("vigilant"))
            return ("Institucional/Governo", "Clero/Religioso");
        if (facs.Contains("winterhold") || cl.Contains("mage") || cl.Contains("wizard") || facs.Contains("jobcourt") || facs.Contains("bard"))
            return ("Acadêmico/Cultural", facs.Contains("bard") || cl.Contains("bard") ? "Bardo" : "Mago/Acadêmico");
        if (facs.Contains("companions") || facs.Contains("thievesguild") || facs.Contains("darkbrotherhood") || facs.Contains("dawnguard") || facs.Contains("blades"))
            return ("Guilda/Facção", "Membro de Facção");
        if (facs.Contains("beggar") || cl.Contains("beggar"))
            return ("Marginal/Hostil", "Mendigo");
        if (cl.Contains("citizen") || cl.Contains("lumber") || facs.Contains("town"))
            return ("Trabalhador/Civil", "Cidadão/Trabalhador");

        return ("Civil/Outro", string.IsNullOrEmpty(classEditorId) ? "Não especificado" : classEditorId);
    }

    public static string ClassifyAiPackage(string? editorId, string procedureCsv, string interruptOverride, bool isScheduled)
    {
        var s = ((editorId ?? "") + " " + procedureCsv).ToLowerInvariant();
        if (interruptOverride is not ("None" or ""))
            return $"Interrupção ({interruptOverride})";
        if (s.Contains("sleep")) return "Sono";
        if (s.Contains("eat")) return "Alimentação";
        if (s.Contains("work") || s.Contains("mine") || s.Contains("forge") || s.Contains("farm") || s.Contains("sweep") || s.Contains("chop") || s.Contains("craft")) return "Trabalho";
        if (s.Contains("services") || s.Contains("vendor") || s.Contains("merchant") || s.Contains("barter")) return "Comércio";
        if (s.Contains("patrol") || s.Contains("guard")) return "Patrulha";
        if (s.Contains("travel") || s.Contains("escort") || s.Contains("follow")) return "Viagem";
        if (s.Contains("train") || s.Contains("practice") || s.Contains("archery") || s.Contains("combat") && s.Contains("dummy")) return "Treinamento";
        if (s.Contains("read") || s.Contains("study") || s.Contains("spell")) return "Estudo";
        if (s.Contains("greet") || s.Contains("conversation") || s.Contains("dialogue") || s.Contains("talk") || s.Contains("listen")) return "Socialização";
        if (s.Contains("combat") || s.Contains("ambush") || s.Contains("flee")) return "Combate";
        if (s.Contains("sit") || s.Contains("drink") || s.Contains("inn") || s.Contains("relax")) return "Lazer";
        if (s.Contains("sandbox")) return "Sandbox";
        return isScheduled ? "Rotina agendada" : "Comportamento condicional";
    }

    public static (string Category, bool IsPlayable, bool IsRadiant, bool IsWorldEncounter, string DoranMotive) ClassifyQuest(
        string? editorId,
        bool hasDisplayName,
        string questTypeRaw,
        int stageCount,
        int objectiveCount,
        bool isRunOnce,
        string? eventCode)
    {
        var ed = (editorId ?? "").ToLowerInvariant();
        var qt = questTypeRaw.ToLowerInvariant();

        bool isWe = ed.StartsWith("we") && (ed.Length <= 6 || char.IsDigit(ed.ElementAtOrDefault(2)) || ed.StartsWith("wejs") || ed.StartsWith("wedl") || ed.StartsWith("wear")) ||
                    ed.StartsWith("dlc1we") || ed.StartsWith("dlc2we");
        if (isWe)
            return ("Encontro de mundo", false, true, true, "Serenity/Exploration");

        bool isSystemOrDialogue = (!hasDisplayName && objectiveCount == 0) ||
                                  ed.StartsWith("dialogue") || ed.StartsWith("wicast") || ed.StartsWith("wispell") ||
                                  ed.Contains("tutorial") || ed.Contains("init") || ed.Contains("handler") || ed.Contains("manager") ||
                                  qt == "none" && !hasDisplayName;

        bool isRadiant = (!isRunOnce && !string.IsNullOrEmpty(eventCode)) ||
                         ed.Contains("radiant") || ed.StartsWith("bq") || ed.StartsWith("cr0") || ed.StartsWith("cr1") ||
                         ed.StartsWith("tgl") || ed.StartsWith("tgr") || ed.StartsWith("dbrecurring") || ed.StartsWith("mgr") ||
                         ed.StartsWith("favor");

        if (isSystemOrDialogue && !isRadiant)
            return ("Interna/Sistema (Não jogável)", false, false, false, "System");

        string cat;
        string motive;
        if (qt.Contains("mainquest") || ed.StartsWith("mq"))
        {
            cat = "Missão principal";
            motive = "Protection/Knowledge";
        }
        else if (qt.Contains("daedric") || ed.StartsWith("da0") || ed.StartsWith("da1"))
        {
            cat = "Dilema / Daédrica";
            motive = "Equipment/Ability";
        }
        else if (qt.Contains("civilwar") || ed.StartsWith("cw"))
        {
            cat = "Guerra Civil";
            motive = "Conquest";
        }
        else if (qt.Contains("mageguild") || qt.Contains("companions") || qt.Contains("darkbrotherhood") || qt.Contains("thievesguild") || qt.Contains("bardscollege") || qt.Contains("dlc01") || qt.Contains("dlc02"))
        {
            cat = isRadiant ? "Facção (Repetível/Radiant)" : "Missão de facção";
            motive = isRadiant ? "Wealth/Reputation" : "Reputation/Knowledge";
        }
        else if (ed.StartsWith("ms11") || ed.StartsWith("ms01") || ed.StartsWith("ms09") || ed.StartsWith("ms14") || ed.Contains("conspiracy") || ed.Contains("murder"))
        {
            cat = "Investigação / Dilema";
            motive = "Knowledge/Justice";
        }
        else if (ed.StartsWith("dun"))
        {
            cat = "Exploração de Dungeon";
            motive = "Exploration/Knowledge";
        }
        else if (isRadiant || ed.StartsWith("favor") || qt.Contains("misc"))
        {
            cat = isRadiant ? "Missão repetível / Favor" : "Tarefa secundária (Misc)";
            motive = ed.Contains("bounty") || ed.StartsWith("bq") ? "Protection" : (ed.Contains("deliver") ? "Equipment/Wealth" : "Reputation/Comfort");
        }
        else
        {
            cat = "Missão secundária";
            motive = "Knowledge/Serenity";
        }

        // Structural candidate for a player-facing quest, not proof of reachability
        // or completion in gameplay. A name alone also occurs on system quests.
        return (cat, hasDisplayName && objectiveCount > 0 && stageCount > 0, isRadiant, false, motive);
    }
}
