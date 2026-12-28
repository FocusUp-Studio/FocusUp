using FocusUp.Application.DTOs;
using FocusUp.Application.Services;
using FocusUp.Common.Exceptions;
using FocusUp.Domain.Enums;
using FocusUp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualBasic;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace FocusUp.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class TasksController : ControllerBase
    {
        private readonly TaskCompletionService _taskCompletionService;
        private readonly TaskService _taskService;
        private readonly XPService _xPService;
        private readonly UserStatsService _userStatsService;

        public TasksController(TaskCompletionService taskCompletionService, TaskService taskService, XPService xPService, UserStatsService userStatsService)
        {
            _taskCompletionService = taskCompletionService;
            _taskService = taskService;
            _xPService = xPService;
            _userStatsService = userStatsService;
        }

        [HttpGet]
        [ProducesResponseType(typeof(IEnumerable<TaskDto>), StatusCodes.Status200OK)]
        public IActionResult GetAllTasks()
        {
            if (!TryGetUserId(out int userId))
                return Unauthorized();

            var userStats = _userStatsService.GetUserStats(userId);
            if (userStats == null)
                return NotFound();

            try
            {
                var tasks = _taskService.GetTaskByUserId(userId).Select(t =>
                {
                    return new TaskDto
                    {
                        Id = t.Id,
                        UserId = t.UserId,
                        CategoryId = t.CategoryId,
                        Title = t.Title,
                        Description = t.Description,
                        Difficulty = t.Difficulty,
                        DurationMin = t.DurationMin,
                        DueDate = t.DueDate,
                        Status = t.Status,
                        CompletedAt = t.CompletedAt,
                        CreatedAt = t.CreatedAt,
                        UpdatedAt = t.UpdatedAt,
                        Xp = _xPService.CalculateXP(t, userStats.StreakCount)
                    };
                });

                return Ok(tasks);
            }
            catch (TaskNotFoundException)
            {
                return NotFound();
            }
            catch (Exception)
            {
                return BadRequest("An unexpected error has occurred.");
            }
        }

        [HttpGet("{id}")]
        [ProducesResponseType(typeof(TaskDto), StatusCodes.Status200OK)]
        public IActionResult GetTaskById(int id)
        {
            if (!TryGetUserId(out int userId))
                return Unauthorized();

            var userStats = _userStatsService.GetUserStats(userId);
            if (userStats == null)
                return NotFound();

            try
            {
                Task? task = _taskService.GetTaskById(id);

                if (task == null)
                    return NotFound();

                if (task.UserId != userId)
                    return Forbid();

                var taskDto = new TaskDto
                {
                    Id = task.Id,
                    UserId = task.UserId,
                    CategoryId = task.CategoryId,
                    Title = task.Title,
                    Description = task.Description,
                    Difficulty = task.Difficulty,
                    DurationMin = task.DurationMin,
                    DueDate = task.DueDate,
                    Status = task.Status,
                    CompletedAt = task.CompletedAt,
                    CreatedAt = task.CreatedAt,
                    UpdatedAt = task.UpdatedAt,
                    Xp = _xPService.CalculateXP(task, userStats.StreakCount)
                };

                return Ok(taskDto);
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        [HttpPost]
        public IActionResult CreateTask([FromBody] CreateTaskRequest createTaskRequest)
        {
            if (!TryGetUserId(out int userId))
                return Unauthorized();

            if (createTaskRequest == null)
                return BadRequest();

            if (!Enum.TryParse(createTaskRequest.Difficulty, true, out TaskDifficultyType taskDifficulty) || !Enum.IsDefined(taskDifficulty))
                return BadRequest("Parsing to TaskDifficultyType failed.");

            try
            {
                var task = new Task(userId, createTaskRequest.Title, createTaskRequest.Description, taskDifficulty, createTaskRequest.DurationMin, Domain.Enums.TaskStatus.Open, createTaskRequest.CategoryId, createTaskRequest.DueDate);

                if (!task.ValidateData())
                    return BadRequest();

                int taskId = _taskService.CreateTask(task);
                return StatusCode(201, taskId);
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
            catch (TaskAlreadyCompletedException)
            {
                return Conflict();
            }
            catch (ArgumentException exception)
            {
                return BadRequest(exception.Message);
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        [HttpPut("{id}")]
        [ProducesResponseType(typeof(TaskUpdateResponse), StatusCodes.Status200OK)]
        public IActionResult UpdateTask(int id, [FromBody] UpdateTaskRequest updateTaskRequest)
        {
            if (!TryGetUserId(out int userId))
                return Unauthorized();

            if (updateTaskRequest == null)
                return BadRequest();

            if (!Enum.TryParse(updateTaskRequest.Difficulty, true, out TaskDifficultyType taskDifficulty) || !Enum.IsDefined(taskDifficulty))
                return BadRequest("Parsing to TaskDifficultyType failed.");

            if (!Enum.TryParse(updateTaskRequest.Status, true, out Domain.Enums.TaskStatus taskStatus) || !Enum.IsDefined(taskStatus))
                return BadRequest("Parsing to TaskStatus failed.");

            try
            {
                Task? task = _taskService.GetTaskById(id);

                if (task == null)
                    return NotFound();

                if (task.UserId != userId)
                    return Forbid();

                if (ValidateStateTransition(task, taskStatus) is { } invalidTransition)
                    return invalidTransition;

                var updatedTask = new Task(task.Id, task.UserId, updateTaskRequest.Title, updateTaskRequest.Description, taskDifficulty, updateTaskRequest.DurationMin, taskStatus, updateTaskRequest.CategoryId, updateTaskRequest.DueDate);

                if (!updatedTask.ValidateData())
                    return BadRequest("Task data is invalid.");

                _taskService.UpdateTask(updatedTask);
                return Ok(new TaskUpdateResponse(updatedTask.Title, updatedTask.Description, updatedTask.Difficulty, updatedTask.DurationMin, updatedTask.CategoryId, updatedTask.DueDate, updatedTask.Status));
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
            catch (TaskAlreadyCompletedException)
            {
                return Conflict();
            }
            catch (ArgumentException exception)
            {
                return BadRequest(exception.Message);
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        private IActionResult? ValidateStateTransition(Task task, Domain.Enums.TaskStatus requestedStatus)
        {
            // Reward-bearing completion is allowed only through /complete.
            // Finished or archived tasks cannot be edited or reopened.
            if (task.Status is Domain.Enums.TaskStatus.Completed or Domain.Enums.TaskStatus.Archived)
                return Conflict();
            return requestedStatus is not (Domain.Enums.TaskStatus.Open or Domain.Enums.TaskStatus.InProgress)
                ? BadRequest("Task completion requires the completion endpoint.")
                : null;
        }

        [HttpDelete("{id}")]
        public IActionResult DeleteTask(int id)
        {
            if (!TryGetUserId(out int userId))
                return Unauthorized();

            try
            {
                Task? task = _taskService.GetTaskById(id);

                if (task == null)
                    return NotFound();

                if (task.UserId != userId)
                    return Forbid();

                if (task.Status == Domain.Enums.TaskStatus.Completed)
                    return Forbid();

                _taskService.DeleteTask(task.Id);
                return Ok();
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        [HttpPost("{id}/complete")]
        [ProducesResponseType(typeof(TaskCompleteDto), StatusCodes.Status200OK)]
        public IActionResult CompleteTask(int id)
        {
            if (!TryGetUserId(out int userId))
                return Unauthorized();

            try
            {
                var taskCompleteDto = _taskCompletionService.CompleteTask(id, userId);
                return Ok(taskCompleteDto);
            }
            catch (TaskNotFoundException)
            {
                return NotFound();
            }
            catch (TaskAlreadyCompletedException)
            {
                return Conflict();
            }
            catch (UnauthorizedTaskAccessException)
            {
                return Forbid();
            }
            catch (Exception)
            {
                return StatusCode(500, "An unexpected error has occurred.");
            }
        }

        private bool TryGetUserId(out int userId)
        {
            userId = 0;

            var userIdClaim =
                User.FindFirst("sub")?.Value
                ?? User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
                ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrWhiteSpace(userIdClaim))
                return false;

            return int.TryParse(userIdClaim, out userId) && userId > 0;
        }
    }
}
