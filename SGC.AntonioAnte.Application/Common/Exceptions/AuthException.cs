using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SGC.AntonioAnte.Application.Common.Exceptions
{
    public class AuthException : Exception
    {
        public string Codigo { get; }

        public int StatusCode { get; }

        public AuthException(
            string codigo,
            string mensaje,
            int statusCode = 401)
            : base(mensaje)
        {
            Codigo = codigo;
            StatusCode = statusCode;
        }
    }
}
