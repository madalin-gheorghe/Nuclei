using System;
using System.Drawing;
using Grasshopper.Kernel;

namespace Nuclei5
{
    public class Nuclei5Info : GH_AssemblyInfo
    {
        public override string Name
        {
            get
            {
                return "Nuclei5";
            }
        }
        public override Bitmap Icon
        {
            get
            {
                //Return a 24x24 pixel bitmap to represent this GHA library.
                return null;
            }
        }
        public override string Description
        {
            get
            {
                //Return a short string describing the purpose of this GHA library.
                return "Neighbour Sensing Models Plugin";
            }
        }
        public override Guid Id
        {
            get
            {
                return new Guid("5b1fbfd2-c666-cde8-ade6-e5840a78efe9");
            }
        }

        public override string AuthorName
        {
            get
            {
                //Return a string identifying you or your company.
                return "Madalin Gheorghe";
            }
        }
        public override string AuthorContact
        {
            get
            {
                //Return a string representing your preferred contact details.
                return "";
            }
        }
    }
}
