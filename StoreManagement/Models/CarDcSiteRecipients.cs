using System;
using System.Collections.Generic;
using System.Linq;

namespace IsseERP.Models
{
    // CAR recipients per DC site, taken from "CAR - Recipients (ALL SITES).xlsx".
    // One sheet = one site. The DC Site dropdown lists these sites (not tbl_Warehouse),
    // and picking one opens a modal with its list so the user can tick who the CAR goes to.
    // To add a site or change a list, edit it here.
    public class CarRecipient
    {
        public string Name { get; set; }
        public string Email { get; set; }
    }

    public class CarRecipientGroup
    {
        public string Name { get; set; }
        public List<CarRecipient> Recipients { get; set; }
    }

    public class CarDcSite
    {
        public string Site { get; set; }
        public List<CarRecipientGroup> Groups { get; set; }
    }

    public static class CarDcSiteRecipients
    {
        private static CarRecipient R(string name, string email) => new CarRecipient { Name = name, Email = email };

        private static CarRecipientGroup G(string name, params CarRecipient[] recipients) =>
            new CarRecipientGroup { Name = name, Recipients = recipients.ToList() };

        public static readonly List<CarDcSite> Sites = new List<CarDcSite>
        {
            new CarDcSite
            {
                Site = "ILOILO",
                Groups = new List<CarRecipientGroup>
                {
                    G("Iloilo Site",
                        R("Glenn Aposaga", "glenn.aposaga@leadlogistics.com.ph"),
                        R("Bernardo Solis Jr.", "bernardo.solis@leadlogistics.com.ph"),
                        R("Lionelf Kent Diel", "lionelf.diel@leadlogistics.com.ph"),
                        R("Pedro Pagulayan Jr.", "pedro.pagulayan@leadlogistics.com.ph"),
                        R("Wilma Redoquerio", "wilma.redoquerio@leadlogistics.com.ph"),
                        R("Francis Josephine Ynalvis", "francis.ynalvis@leadlogistics.com.ph")),
                    G("SCM Department",
                        R("Annie Rose Reyes", "annie.reyes@leadlogistics.com.ph"),
                        R("Matthew Marcaida", "matthew.marcaida@leadlogistics.com.ph"),
                        R("Rosario Oblepias", "rosario.oblepias@leadlogistics.com.ph"),
                        R("Anamay Mandigma", "anamay.mandigma@leadlogistics.com.ph"),
                        R("Angie Subang", "angie.subang@leadlogistics.com.ph")),
                    G("Transportation Department",
                        R("Michael De Roxas", "michael.deroxas@leadlogistics.com.ph"),
                        R("Maria Cecilia San Jose", "maria.sanjose@leadlogistics.com.ph"))
                }
            },
            new CarDcSite
            {
                Site = "MARIKINA",
                Groups = new List<CarRecipientGroup>
                {
                    G("QA Department",
                        R("QA", "qa@leadlogistics.com.ph"),
                        R("Wilma Redoquerio", "wilma.redoquerio@leadlogistics.com.ph")),
                    G("Operations Department",
                        R("Alexander Castillo", "alexander.castillo@leadlogistics.com.ph"),
                        R("Menandro Oligane", "menandro.oligane@leadlogistics.com.ph"),
                        R("Aby Maquiraya", "aby.maquiraya@leadlogistics.com.ph"),
                        R("Mark Anthony Ibanez", "markanthony.ibanez@leadlogistics.com.ph"),
                        R("Mark Joshua Garcia", "markjoshua.garcia@leadlogistics.com.ph"),
                        R("Richelle Rances", "richelle.rances@leadlogistics.com.ph")),
                    G("Site Heads",
                        R("Brian Alipar", "brian.alipar@leadlogistics.com.ph"),
                        R("Decelyn Armamento", "decelyn.armamento@leadlogistics.com.ph"),
                        R("Glenn Aposaga", "glenn.aposaga@leadlogistics.com.ph"),
                        R("Bernard Ortega", "bernard.ortega@leadlogistics.com.ph")),
                    G("Transportation Department",
                        R("Michael De Roxas", "michael.deroxas@leadlogistics.com.ph"),
                        R("Joshua Francisco", "joshua.francisco@leadlogistics.com.ph"),
                        R("Arlene Castro", "arlene.castro@leadlogistics.com.ph"),
                        R("Truck Coordinator", "truckcoordinator@leadlogistics.com.ph")),
                    G("Engineering Department",
                        R("Rehz Lantay", "rehz.lantay@leadlogistics.com.ph")),
                    G("HR Department",
                        R("Liberty Braganza", "liberty.braganza@leadlogistics.com.ph"),
                        R("Jeramie Depona", "jeramie.depona@leadlogistics.com.ph"),
                        R("Patricia Mabulac", "patricia.mabulac@leadlogistics.com.ph"))
                }
            },
            new CarDcSite
            {
                Site = "CEBU",
                Groups = new List<CarRecipientGroup>
                {
                    G("QA Department",
                        R("Wilma Redoquerio", "wilma.redoquerio@leadlogistics.com.ph"),
                        R("Francis Ynalvis", "francis.ynalvis@leadlogistics.com.ph"),
                        R("Josephine Reguero", "josephine.reguero@leadlogistics.com.ph"),
                        R("Frennyla Lacumba", "frennyla.lacumba@leadlogistics.com.ph")),
                    G("Operations Department",
                        R("Almar Lumaad", "almar.lumaad@leadlogistics.com.ph"),
                        R("Homer Dotollo", "homer.dotollo@leadlogistics.com.ph"),
                        R("Raymond Lodiomon", "raymond.lodiomon@leadlogistics.com.ph")),
                    G("Site Heads",
                        R("Decelyn Armamento", "decelyn.armamento@leadlogistics.com.ph")),
                    G("Transportation Department",
                        R("Cheilly Sandot", "cheilly.sandot@leadlogistics.com.ph"),
                        R("Jeremy Galarse", "jeremy.galarse@leadlogistics.com.ph")),
                    G("3rd Party Warehouse",
                        R("Raymund Belarmino", "raymund.belarmino@gmail.com"),
                        R("Efrenette Tia", "efrenettetia@gmail.com"),
                        R("Nickey Asunto", "nickey.asunto@bigbluecoldstorage.com"))
                }
            },
            new CarDcSite
            {
                Site = "CDO",
                Groups = new List<CarRecipientGroup>
                {
                    G("Operations Department",
                        R("Brian Alipar", "brian.alipar@leadlogistics.com.ph"),
                        R("CDO Operations", "cdo_ops@leadlogistics.com.ph")),
                    G("Mets CDO Operations",
                        R("Liza Maestrado", "liza.maestrado@mcssi.ph")),
                    G("QA Department",
                        R("Wilma Redoquerio", "wilma.redoquerio@leadlogistics.com.ph"),
                        R("Francis Ynalvis", "francis.ynalvis@leadlogistics.com.ph"),
                        R("Pedro Pagulayan", "pedro.pagulayan@leadlogistics.com.ph")),
                    G("Transportation Department",
                        R("Michael De Roxas", "michael.deroxas@leadlogistics.com.ph"),
                        R("CDO Dispatcher", "cdodispatcher@leadlogistics.com.ph"))
                }
            },
            new CarDcSite
            {
                Site = "CARMONA",
                Groups = new List<CarRecipientGroup>
                {
                    G("Operations Department",
                        R("Bernard Ortega", "bernard.ortega@leadlogistics.com.ph"),
                        R("Wilma Redoquerio", "wilma.redoquerio@leadlogistics.com.ph"),
                        R("QA", "qa@leadlogistics.com.ph"),
                        R("Erick Robrigado", "eric.robrigado@leadlogistics.com.ph"),
                        R("Billy Jay Pelos", "billy.pelos@leadlogistics.com.ph"),
                        R("Syrine Videña", "syrine.videna@leadlogistics.com.ph"),
                        R("Zebedee P. Sadia Jr", "zebedee.sadia@leadlogistics.com.ph"),
                        R("Richelle Rances", "richelle.rances@leadlogistics.com.ph"),
                        R("Jamaica Vicencio", "jamaica.vicencio@leadlogistics.com.ph"),
                        R("Jersey Kyle Linayao", "jerseykyle.linayao@leadlogistics.com.ph"),
                        R("Jona Eve Esmabe", "jona.esmabe@leadlogistics.com.ph"),
                        R("Roberto Orjalo Jr.", "roberto.orjalo@leadlogistics.com.ph")),
                    G("Transportation Department",
                        R("Michael De Roxas", "michael.deroxas@leadlogistics.com.ph"),
                        R("Arlene Castro", "arlene.castro@leadlogistics.com.ph"),
                        R("Edmund Sapulmo", "edmund.sapulmo@leadlogistics.com.ph"),
                        R("John Hendrix Mercado", "john.mercado@leadlogistics.com.ph"),
                        R("Jemvo Parohinog", "jemvo.parohinog@leadlogistics.com.ph"),
                        R("Ana Luisa Postrado", "ana.postrado@leadlogistics.com.ph"),
                        R("Truck Coordinator Carmona", "truckcoor.carmona@leadlogistics.com.ph"),
                        R("Wilma Redoquerio", "wilma.redoquerio@leadlogistics.com.ph"),
                        R("QA", "qa@leadlogistics.com.ph")),
                    G("Facility and Engineering Department",
                        R("Jerome Buenaventura", "jerome.buenaventura@leadlogistics.com.ph"),
                        R("Rehz Lantay", "rehz.lantay@leadlogistics.com.ph"),
                        R("Wilma Redoquerio", "wilma.redoquerio@leadlogistics.com.ph"),
                        R("QA", "qa@leadlogistics.com.ph")),
                    G("HR and Admin Department",
                        R("Alpha Alvarez", "alpha.alvarez@leadlogistics.com.ph"),
                        R("Liberty Braganza", "liberty.braganza@leadlogistics.com.ph"),
                        R("Jeramie Depona", "jeramie.depona@leadlogistics.com.ph"),
                        R("Patricia Ann Mabulac", "patricia.mabulac@leadlogistics.com.ph"),
                        R("Wilma Redoquerio", "wilma.redoquerio@leadlogistics.com.ph"),
                        R("QA", "qa@leadlogistics.com.ph"))
                }
            }
        };

    }
}
