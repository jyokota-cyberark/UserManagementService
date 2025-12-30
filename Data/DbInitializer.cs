using UserManagementService.Data;
using UserManagementService.Models;
using UserManagementService.Services;

namespace UserManagementService.Data;

public static class DbInitializer
{
    // Default password for all test users (except admin which has its own)
    private const string DEFAULT_PASSWORD = "Password123!";
    
    public static void Initialize(ApplicationDbContext context, IPasswordService? passwordService = null)
    {
        context.Database.EnsureCreated();

        // Check if data already exists
        if (context.Users.Any())
        {
            return; // Database has been seeded
        }

        var users = new User[]
        {
            new User
            {
                FirstName = "System",
                LastName = "Administrator",
                Username = "admin",
                Email = "admin@system.local",
                PhoneNumber = "+1-555-0000",
                Department = "System Administration",
                JobTitle = "System Administrator",
                Address = "System",
                City = "System",
                Country = "System",
                DateOfBirth = new DateTime(2000, 1, 1),
                Bio = "System break glass administrator account",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword("Admin123!") ?? "system_placeholder"
            },
            new User
            {
                FirstName = "John",
                LastName = "Doe",
                Username = "john.doe",
                Email = "john.doe@example.com",
                PhoneNumber = "+1-555-0101",
                Department = "Engineering",
                JobTitle = "Senior Software Engineer",
                Address = "123 Main Street",
                City = "San Francisco",
                Country = "USA",
                DateOfBirth = new DateTime(1985, 3, 15),
                Bio = "Passionate software engineer with 10+ years of experience in building scalable web applications.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Jane",
                LastName = "Smith",
                Username = "jane.smith",
                Email = "jane.smith@example.com",
                PhoneNumber = "+1-555-0102",
                Department = "Product Management",
                JobTitle = "Product Manager",
                Address = "456 Oak Avenue",
                City = "New York",
                Country = "USA",
                DateOfBirth = new DateTime(1990, 7, 22),
                Bio = "Product manager focused on user experience and delivering value to customers.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Michael",
                LastName = "Johnson",
                Username = "michael.johnson",
                Email = "michael.johnson@example.com",
                PhoneNumber = "+1-555-0103",
                Department = "Design",
                JobTitle = "UX Designer",
                Address = "789 Pine Road",
                City = "Seattle",
                Country = "USA",
                DateOfBirth = new DateTime(1988, 11, 8),
                Bio = "Creative designer with a passion for creating intuitive and beautiful user interfaces.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Emily",
                LastName = "Brown",
                Username = "emily.brown",
                Email = "emily.brown@example.com",
                PhoneNumber = "+1-555-0104",
                Department = "Marketing",
                JobTitle = "Marketing Director",
                Address = "321 Elm Street",
                City = "Austin",
                Country = "USA",
                DateOfBirth = new DateTime(1987, 5, 30),
                Bio = "Strategic marketing professional with expertise in digital marketing and brand management.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "David",
                LastName = "Wilson",
                Username = "david.wilson",
                Email = "david.wilson@example.com",
                PhoneNumber = "+1-555-0105",
                Department = "Engineering",
                JobTitle = "DevOps Engineer",
                Address = "654 Maple Drive",
                City = "Boston",
                Country = "USA",
                DateOfBirth = new DateTime(1992, 9, 12),
                Bio = "DevOps specialist focused on automation, CI/CD, and cloud infrastructure.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Sarah",
                LastName = "Davis",
                Username = "sarah.davis",
                Email = "sarah.davis@example.com",
                PhoneNumber = "+1-555-0106",
                Department = "Human Resources",
                JobTitle = "HR Manager",
                Address = "987 Birch Lane",
                City = "Chicago",
                Country = "USA",
                DateOfBirth = new DateTime(1986, 2, 18),
                Bio = "HR professional dedicated to creating positive workplace culture and employee development.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Robert",
                LastName = "Martinez",
                Username = "robert.martinez",
                Email = "robert.martinez@example.com",
                PhoneNumber = "+1-555-0107",
                Department = "Sales",
                JobTitle = "Sales Manager",
                Address = "147 Cedar Court",
                City = "Miami",
                Country = "USA",
                DateOfBirth = new DateTime(1984, 12, 5),
                Bio = "Results-driven sales leader with a track record of exceeding targets and building strong client relationships.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Lisa",
                LastName = "Anderson",
                Username = "lisa.anderson",
                Email = "lisa.anderson@example.com",
                PhoneNumber = "+1-555-0108",
                Department = "Engineering",
                JobTitle = "QA Engineer",
                Address = "258 Spruce Way",
                City = "Portland",
                Country = "USA",
                DateOfBirth = new DateTime(1991, 6, 25),
                Bio = "Detail-oriented QA engineer ensuring product quality through comprehensive testing strategies.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "James",
                LastName = "Taylor",
                Username = "james.taylor",
                Email = "james.taylor@example.com",
                PhoneNumber = "+1-555-0109",
                Department = "Finance",
                JobTitle = "Financial Analyst",
                Address = "369 Willow Place",
                City = "Denver",
                Country = "USA",
                DateOfBirth = new DateTime(1989, 4, 14),
                Bio = "Financial analyst with expertise in data analysis and strategic financial planning.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Jennifer",
                LastName = "Thomas",
                Username = "jennifer.thomas",
                Email = "jennifer.thomas@example.com",
                PhoneNumber = "+1-555-0110",
                Department = "Customer Support",
                JobTitle = "Support Lead",
                Address = "741 Aspen Boulevard",
                City = "Phoenix",
                Country = "USA",
                DateOfBirth = new DateTime(1993, 8, 20),
                Bio = "Customer support professional committed to delivering exceptional service and resolving issues efficiently.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "William",
                LastName = "Garcia",
                Email = "william.garcia@example.com",
                PhoneNumber = "+1-555-0111",
                Department = "Engineering",
                JobTitle = "Frontend Developer",
                Address = "852 Poplar Street",
                City = "Los Angeles",
                Country = "USA",
                DateOfBirth = new DateTime(1994, 1, 10),
                Bio = "Frontend developer specializing in React and modern JavaScript frameworks.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Amanda",
                LastName = "Rodriguez",
                Email = "amanda.rodriguez@example.com",
                PhoneNumber = "+1-555-0112",
                Department = "Engineering",
                JobTitle = "Backend Developer",
                Address = "963 Walnut Avenue",
                City = "Dallas",
                Country = "USA",
                DateOfBirth = new DateTime(1988, 10, 28),
                Bio = "Backend developer with strong experience in .NET, databases, and API design.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Christopher",
                LastName = "Lee",
                Email = "christopher.lee@example.com",
                PhoneNumber = "+1-555-0113",
                Department = "Operations",
                JobTitle = "Operations Manager",
                Address = "159 Hickory Road",
                City = "Atlanta",
                Country = "USA",
                DateOfBirth = new DateTime(1983, 7, 7),
                Bio = "Operations manager focused on process optimization and team efficiency.",
                IsActive = false,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Michelle",
                LastName = "White",
                Email = "michelle.white@example.com",
                PhoneNumber = "+1-555-0114",
                Department = "Design",
                JobTitle = "Graphic Designer",
                Address = "357 Cherry Lane",
                City = "San Diego",
                Country = "USA",
                DateOfBirth = new DateTime(1995, 3, 3),
                Bio = "Creative graphic designer with a passion for visual storytelling and brand identity.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            },
            new User
            {
                FirstName = "Daniel",
                LastName = "Harris",
                Email = "daniel.harris@example.com",
                PhoneNumber = "+1-555-0115",
                Department = "Engineering",
                JobTitle = "Mobile Developer",
                Address = "468 Magnolia Drive",
                City = "Philadelphia",
                Country = "USA",
                DateOfBirth = new DateTime(1990, 11, 16),
                Bio = "Mobile developer experienced in iOS and Android app development.",
                IsActive = true,
                PasswordHash = passwordService?.HashPassword(DEFAULT_PASSWORD) ?? "password_placeholder"
            }
        };

        context.Users.AddRange(users);
        context.SaveChanges();
    }
}
