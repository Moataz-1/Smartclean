using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Smartclean.Application.Interfaces;
using System.Security.Claims;

namespace Smartclean.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public abstract class BaseController : ControllerBase
    {
        protected readonly IUnitOfWork _work;
        protected readonly IMapper _mapper;

        protected string? CurrentUserId =>
            User.FindFirstValue(ClaimTypes.NameIdentifier);

        public BaseController(IUnitOfWork work, IMapper mapper)
        {
            _work = work;
            _mapper = mapper;
        }
    }
}

