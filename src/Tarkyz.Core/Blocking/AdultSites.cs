using System.Collections.Generic;
using System.Linq;

namespace Tarkyz.Core.Blocking;

/// <summary>
/// The best known adult sites, blocked together by one switch of a rule. Short on purpose: the
/// hosts file slows Windows down with tens of thousands of lines. The browser extension
/// recognises the others by their address (see « adultHost » in extension/adresses.js).
/// </summary>
public static class AdultSites
{
    /// <summary>One of these sites, or a subdomain of one.</summary>
    public static bool Covers(string domain) => Domains.Any(d => domain == d || SiteCatalog.IsUnder(domain, d));

    public static IReadOnlyList<string> Domains { get; } = new[]
    {
        // Videos
        "pornhub.com", "pornhub.org", "pornhubpremium.com", "xvideos.com", "xvideos.es", "xvideos2.com", "xvideos3.com",
        "xnxx.com", "xnxx.es", "xnxx.tv", "xhamster.com", "xhamster.desi", "xhamster2.com", "xhamster3.com",
        "redtube.com", "youporn.com", "tube8.com", "spankbang.com", "eporner.com", "beeg.com", "tnaflix.com",
        "empflix.com", "drtuber.com", "txxx.com", "hclips.com", "hdzog.com", "upornia.com", "vjav.com",
        "thumbzilla.com", "youjizz.com", "motherless.com", "porntrex.com", "porn.com", "pornone.com", "4tube.com",
        "fuq.com", "sunporno.com", "nuvid.com", "alohatube.com", "ixxx.com", "tubegalore.com", "xmoviesforyou.com",
        "hqporner.com", "daftsex.com", "sxyprn.com", "tukif.com", "tukif.porn", "jacquieetmichel.net",
        "jacquieetmicheltv.net", "missav.com", "missav.ws", "javhd.com", "noodlemagazine.com",
        // Studios
        "brazzers.com", "bangbros.com", "naughtyamerica.com", "realitykings.com", "digitalplayground.com",
        "mofos.com", "blacked.com", "vixen.com", "tushy.com", "dorcelclub.com", "dorcel.com",
        // Live
        "chaturbate.com", "stripchat.com", "bongacams.com", "livejasmin.com", "cam4.com", "cam4.fr", "camsoda.com",
        "myfreecams.com", "flirt4free.com", "streamate.com", "xlovecam.com", "imlive.com",
        // Subscriptions
        "onlyfans.com", "fansly.com", "mym.fans", "manyvids.com", "clips4sale.com",
        // Drawings, stories, pictures
        "nhentai.net", "e-hentai.org", "exhentai.org", "hentaihaven.xxx", "hanime.tv", "hitomi.la", "rule34.xxx",
        "rule34video.com", "gelbooru.com", "literotica.com", "xgroovy.com", "imagefap.com", "erome.com",
        "coomer.su", "coomer.st", "fapello.com", "thothub.to",
        // Lists of sites
        "theporndude.com", "adultfriendfinder.com"
    };
}
